using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Text.Json;
using System.Text.RegularExpressions;
using MongoDB.Driver;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Flujo de reserva: Pantalla 8 (asientos), 9 (pasajeros) y 10 (confirmar). Requiere sesión.
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class ReservasController : Controller
    {
        private readonly ILogger<ReservasController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _reservas;

        public ReservasController(ILogger<ReservasController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas reservas)
        {
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _reservas = reservas;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // ================= PANTALLA 8: SELECCIÓN DE ASIENTO =================
        // GET: /Reservas/SeleccionAsiento/{id}?pasajeros=2
        public async Task<IActionResult> SeleccionAsiento(string id, int pasajeros = 1)
        {
            pasajeros = Math.Clamp(pasajeros, 1, 7);   // RN-03: máximo 7

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(id);
                if (vuelo == null)
                {
                    TempData["Error"] = "El vuelo seleccionado no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                var aeronave = await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (aeronave == null)   // RNP-01
                {
                    TempData["Error"] = "Este vuelo aún no tiene aeronave asignada; sus asientos no pueden reservarse.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                await CargarDatosAsync(vuelo, aeronave, pasajeros, null);

                if ((int)ViewBag.Disponibles < pasajeros)
                {
                    TempData["Error"] = (int)ViewBag.Disponibles == 0
                        ? "No quedan asientos disponibles en este vuelo."
                        : "Solo quedan " + (int)ViewBag.Disponibles + " asiento(s) y usted necesita " + pasajeros + ".";
                    return Redirect("/Vuelos/Disponibilidad/" + id + "?pasajeros=" + pasajeros);
                }

                return View(vuelo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la selección de asientos del vuelo {VueloId}.", id);
                TempData["Error"] = "No se pudo cargar la selección de asientos. Intente nuevamente.";
                return RedirectToAction("Buscar", "Vuelos");
            }
        }

        // ================= PANTALLA 9: DATOS DE LOS PASAJEROS =================
        // GET: /Reservas/Pasajeros
        public async Task<IActionResult> Pasajeros()
        {
            var (vueloId, cantidad, asientos) = LeerSeleccion();
            if (vueloId == null)
            {
                TempData["Error"] = "Primero busque un vuelo y seleccione sus asientos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(vueloId);
                var aeronave = vuelo == null ? null : await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                await PrepararPasajerosAsync(vuelo, aeronave, cantidad, asientos);
                return View(LeerDatosGuardados(cantidad));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir los datos de los pasajeros.");
                TempData["Error"] = "No se pudo cargar el formulario de pasajeros. Intente nuevamente.";
                return RedirectToAction("Buscar", "Vuelos");
            }
        }

        // POST: valida cada pasajero en el servidor y guarda los datos en sesión (aún no es una reserva)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pasajeros(List<Pasajero> pasajeros)
        {
            var (vueloId, cantidad, asientos) = LeerSeleccion();
            if (vueloId == null || pasajeros == null || pasajeros.Count != cantidad)
            {
                TempData["Error"] = "La selección de asientos ya no es válida. Vuelva a seleccionarlos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            // El identificador lo genera el servidor: no se valida lo que no llena el usuario
            for (int k = 0; k < pasajeros.Count; k++) ModelState.Remove("pasajeros[" + k + "]._id");

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(vueloId);
                var aeronave = vuelo == null ? null : await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                var colPasajeros = _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros);
                var colAsignaciones = _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones);

                for (int i = 0; i < pasajeros.Count; i++)
                {
                    var p = pasajeros[i];
                    ValidarFormato(p, i);

                    // No repetir el mismo documento en la misma reserva
                    for (int j = 0; j < i; j++)
                    {
                        if (pasajeros[j].tipoDocumentoCodigo == p.tipoDocumentoCodigo && pasajeros[j].numeroDocumento == p.numeroDocumento
                            && !string.IsNullOrEmpty(p.numeroDocumento))
                        {
                            ModelState.AddModelError("pasajeros[" + i + "].numeroDocumento", "Este documento ya fue ingresado para otro pasajero de esta reserva.");
                            break;
                        }
                    }

                    // Un pasajero no puede tener dos asientos vigentes en el mismo vuelo (UX_RPV_PasajeroActivo)
                    if (!ModelState.ContainsKey("pasajeros[" + i + "].numeroDocumento") ||
                        ModelState["pasajeros[" + i + "].numeroDocumento"]!.Errors.Count == 0)
                    {
                        var existente = await colPasajeros
                            .Find(x => x.tipoDocumento!.codigo == p.tipoDocumentoCodigo && x.numeroDocumento == p.numeroDocumento)
                            .FirstOrDefaultAsync();
                        if (existente != null)
                        {
                            bool yaTieneAsiento = await colAsignaciones
                                .Find(a => a.pasajeroId == existente._id && a.vueloId == vueloId
                                           && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA"))
                                .AnyAsync();
                            if (yaTieneAsiento)
                            {
                                ModelState.AddModelError("pasajeros[" + i + "].numeroDocumento", "Este pasajero ya tiene un asiento en este vuelo.");
                            }
                        }
                    }
                }

                if (!ModelState.IsValid)
                {
                    await PrepararPasajerosAsync(vuelo, aeronave, cantidad, asientos);
                    return View(pasajeros);
                }

                HttpContext.Session.SetString("res_datos", JsonSerializer.Serialize(pasajeros));
                TempData["Exito"] = "Datos de los pasajeros guardados.";
                return Redirect("/Reservas/Confirmar");   // Pantalla 10 (siguiente paso)
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar los datos de los pasajeros.");
                TempData["Error"] = "No se pudieron validar los datos. Intente nuevamente.";
                return RedirectToAction("Buscar", "Vuelos");
            }
        }


        // ================= PANTALLA 10: CONFIRMAR RESERVA =================
        // GET: /Reservas/Confirmar  (resumen; todavía NO se ha creado nada en la base)
        public async Task<IActionResult> Confirmar()
        {
            var (vueloId, cantidad, asientos) = LeerSeleccion();
            var pasajeros = LeerPasajerosSesion(cantidad);
            if (vueloId == null || pasajeros == null)
            {
                TempData["Error"] = "Primero seleccione los asientos y complete los datos de los pasajeros.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(vueloId);
                var aeronave = vuelo == null ? null : await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                await PrepararPasajerosAsync(vuelo, aeronave, cantidad, asientos);
                await PrepararResumenAsync(vuelo, cantidad);
                ViewBag.ListaPasajeros = pasajeros;
                return View(vuelo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la confirmación de la reserva.");
                TempData["Error"] = "No se pudo cargar el resumen de la reserva. Intente nuevamente.";
                return RedirectToAction("Buscar", "Vuelos");
            }
        }

        // POST: crea reserva + asignaciones + compra PENDIENTE. Los índices únicos de Mongo deciden si el asiento sigue libre.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(bool aceptaCondiciones)
        {
            var (vueloId, cantidad, asientos) = LeerSeleccion();
            var pasajeros = LeerPasajerosSesion(cantidad);
            if (vueloId == null || pasajeros == null)
            {
                TempData["Error"] = "La selección ya no es válida. Vuelva a iniciar la reserva.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(vueloId);
                var aeronave = vuelo == null ? null : await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                if (!aceptaCondiciones)
                {
                    await PrepararPasajerosAsync(vuelo, aeronave, cantidad, asientos);
                    await PrepararResumenAsync(vuelo, cantidad);
                    ViewBag.ListaPasajeros = pasajeros;
                    ModelState.AddModelError("aceptaCondiciones", "Debe aceptar las condiciones de la reserva.");
                    return View(vuelo);
                }

                // Clave de idempotencia: la misma durante todo el proceso, así un doble clic no crea dos reservas
                var clave = HttpContext.Session.GetString("res_clave");
                if (string.IsNullOrEmpty(clave))
                {
                    clave = Guid.NewGuid().ToString();
                    HttpContext.Session.SetString("res_clave", clave);
                }

                var rutas = await _vuelos.RutasAsync();
                var ruta = rutas[vuelo.rutaId];
                var frecuencia = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId);

                var (reserva, _) = await _reservas.CrearReservaAsync(UsuarioId, vuelo, aeronave, ruta, frecuencia, asientos, pasajeros, clave);

                // La reserva ya existe: se limpia la selección temporal
                foreach (var k in new[] { "res_vueloId", "res_pasajeros", "res_asientos", "res_datos", "res_clave" })
                    HttpContext.Session.Remove(k);

                TempData["Exito"] = "Reserva " + reserva.codigoReserva + " creada. Tiene 24 horas para pagarla.";
                return Redirect("/Compras/Pagar/" + reserva._id);   // Pantalla 11
            }
            catch (AsientoNoDisponibleException ex)
            {
                // Otra persona ganó el asiento: se vuelve al mapa con el estado actualizado
                _logger.LogInformation("Conflicto de asiento al confirmar: {Mensaje}", ex.Message);
                HttpContext.Session.Remove("res_datos");
                HttpContext.Session.Remove("res_clave");
                TempData["Error"] = ex.Message;
                return Redirect("/Reservas/SeleccionAsiento/" + vueloId + "?pasajeros=" + cantidad);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la reserva del vuelo {VueloId}.", vueloId);
                TempData["Error"] = "No se pudo crear la reserva. Intente nuevamente.";
                return RedirectToAction("Confirmar");
            }
        }

        // Totales para el resumen (el precio ya incluye IVA 15 %)
        private async Task PrepararResumenAsync(Vuelo vuelo, int cantidad)
        {
            var rutas = await _vuelos.RutasAsync();
            var tarifa = rutas[vuelo.rutaId].tarifaReferencial;
            var total = tarifa * cantidad;
            var (subtotal, iva) = PoliticasAerolinea.SepararIva(total);
            ViewBag.Tarifa = tarifa;
            ViewBag.Subtotal = subtotal;
            ViewBag.Iva = iva;
            ViewBag.Total = total;
        }

        private List<Pasajero>? LeerPasajerosSesion(int cantidad)
        {
            var json = HttpContext.Session.GetString("res_datos");
            if (string.IsNullOrEmpty(json) || cantidad < 1) return null;
            var lista = JsonSerializer.Deserialize<List<Pasajero>>(json);
            return lista != null && lista.Count == cantidad ? lista : null;
        }

        // ================= PANTALLA 13: MIS RESERVAS =================
        // GET: /Reservas/MisReservas?estado=PENDIENTE
        public async Task<IActionResult> MisReservas(string? estado)
        {
            try
            {
                await _reservas.ExpirarVencidasAsync();

                var filtro = Builders<Reserva>.Filter.Eq(r => r.usuarioId, UsuarioId);
                if (!string.IsNullOrEmpty(estado))
                    filtro &= Builders<Reserva>.Filter.Eq(r => r.estado, estado);

                var lista = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas)
                    .Find(filtro).SortByDescending(r => r.fechaCreacion).ToListAsync();

                foreach (var kv in await _reservas.ContextoAsync(lista)) ViewData[kv.Key] = kv.Value;
                ViewBag.Estado = estado ?? "";
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar las reservas del usuario.");
                TempData["Error"] = "No se pudieron cargar sus reservas. Intente nuevamente.";
                return View(new List<Reserva>());
            }
        }

        // ================= PANTALLA 14: GESTIONAR / CANCELAR =================
        // GET: /Reservas/Gestionar/{id}
        public async Task<IActionResult> Gestionar(string id)
        {
            try
            {
                var reserva = await BuscarReservaPermitidaAsync(id);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas");
                }

                await CargarGestionAsync(reserva);
                return View(reserva);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cargar la reserva. Intente nuevamente.";
                return RedirectToAction("MisReservas");
            }
        }

        // POST: cancelar (aplica la política de reembolso 100 % / 50 % / 0 %)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(string id)
        {
            try
            {
                var reserva = await BuscarReservaPermitidaAsync(id);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas");
                }

                var resultado = await _reservas.CancelarAsync(id);
                TempData["Exito"] = resultado.PorcentajeReembolso == 0 && resultado.Reembolso == 0
                    ? "Reserva cancelada. Los asientos quedaron liberados."
                    : "Reserva cancelada. Reembolso del " + resultado.PorcentajeReembolso + " %: " + PoliticasAerolinea.Dinero(resultado.Reembolso) + " (simulado).";
                return RedirectToAction("MisReservas");
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;      // regla de negocio (p. ej. menos de 24 h)
                return RedirectToAction("Gestionar", new { id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cancelar la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cancelar la reserva. Intente nuevamente.";
                return RedirectToAction("Gestionar", new { id });
            }
        }

        // El pasajero solo ve sus reservas; el Counter puede atender cualquiera
        private async Task<Reserva?> BuscarReservaPermitidaAsync(string id)
        {
            if (string.IsNullOrEmpty(id) || !MongoDB.Bson.ObjectId.TryParse(id, out _)) return null;
            var reserva = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null) return null;
            if (reserva.usuarioId != UsuarioId && !User.IsInRole(RolesSistema.Counter)) return null;
            return reserva;
        }

        private async Task CargarGestionAsync(Reserva reserva)
        {
            foreach (var kv in await _reservas.ContextoAsync(new[] { reserva })) ViewData[kv.Key] = kv.Value;

            // Reembolso que se aplicaría hoy
            var asig = ((Dictionary<string, List<Asignacion>>)ViewBag.Asignaciones).GetValueOrDefault(reserva._id) ?? new();
            var vuelos = (Dictionary<string, Vuelo>)ViewBag.VuelosDic;
            var rutas = (Dictionary<string, Ruta>)ViewBag.Rutas;
            DateTime? primera = null;
            foreach (var a in asig)
            {
                var v = vuelos[a.vueloId];
                var f = rutas[v.rutaId].frecuencias.First(x => x.idSql == v.frecuenciaId);
                var salida = PoliticasAerolinea.Salida(v, f);
                if (primera == null || salida < primera) primera = salida;
            }
            ViewBag.PrimeraSalida = primera;
            ViewBag.PorcentajeReembolso = primera == null ? 0 : PoliticasAerolinea.PorcentajeReembolso(primera.Value, DateTime.Now);
        }

        // ---- Apoyo de la pantalla 9 ----

        // Lee de la sesión lo que se eligió en la pantalla 8
        private (string? VueloId, int Cantidad, List<int> Asientos) LeerSeleccion()
        {
            var vueloId = HttpContext.Session.GetString("res_vueloId");
            var cantidad = HttpContext.Session.GetInt32("res_pasajeros") ?? 0;
            var csv = HttpContext.Session.GetString("res_asientos");
            var asientos = string.IsNullOrEmpty(csv)
                ? new List<int>()
                : csv.Split(',').Select(int.Parse).ToList();

            if (string.IsNullOrEmpty(vueloId) || cantidad < 1 || asientos.Count != cantidad)
                return (null, 0, new List<int>());
            return (vueloId, cantidad, asientos);
        }

        // Si el usuario regresó a esta pantalla, se conservan los datos ya escritos
        private List<Pasajero> LeerDatosGuardados(int cantidad)
        {
            var json = HttpContext.Session.GetString("res_datos");
            if (!string.IsNullOrEmpty(json))
            {
                var lista = JsonSerializer.Deserialize<List<Pasajero>>(json);
                if (lista != null && lista.Count == cantidad) return lista;
            }
            return Enumerable.Range(0, cantidad).Select(_ => new Pasajero { tipoDocumentoCodigo = "CEDULA" }).ToList();
        }

        private async Task PrepararPasajerosAsync(Vuelo vuelo, Aeronave aeronave, int cantidad, List<int> asientos)
        {
            await CargarDatosAsync(vuelo, aeronave, cantidad, null);
            ViewBag.Vuelo = vuelo;
            ViewBag.CodigosAsiento = asientos
                .Select(n => aeronave.asientos.First(a => a.numeroAsiento == n).codigo)
                .ToList();
        }

        // Formato del documento y de la fecha de nacimiento (se repite en el servidor lo que valida el cliente)
        private void ValidarFormato(Pasajero p, int i)
        {
            p.numeroDocumento = (p.numeroDocumento ?? "").Trim().ToUpper();
            p.nombres = (p.nombres ?? "").Trim();
            p.apellidos = (p.apellidos ?? "").Trim();
            string clave = "pasajeros[" + i + "].";

            if (p.tipoDocumentoCodigo != "CEDULA" && p.tipoDocumentoCodigo != "PASAPORTE")
            {
                ModelState.AddModelError(clave + "tipoDocumentoCodigo", "Seleccione Cédula o Pasaporte.");
            }
            else if (p.tipoDocumentoCodigo == "CEDULA" && !Regex.IsMatch(p.numeroDocumento, @"^\d{10}$"))
            {
                ModelState.AddModelError(clave + "numeroDocumento", "La cédula debe tener 10 dígitos.");
            }
            else if (p.tipoDocumentoCodigo == "PASAPORTE" && !Regex.IsMatch(p.numeroDocumento, @"^[A-Z0-9]{5,20}$"))
            {
                ModelState.AddModelError(clave + "numeroDocumento", "El pasaporte debe tener de 5 a 20 caracteres alfanuméricos.");
            }

            if (p.fechaNacimiento != null && (p.fechaNacimiento.Value.Date <= new DateTime(1900, 1, 1) || p.fechaNacimiento.Value.Date > DateTime.Today))
            {
                ModelState.AddModelError(clave + "fechaNacimiento", "La fecha de nacimiento debe ser posterior al 01/01/1900 y no futura.");
            }
        }

        // POST: el servidor REVALIDA todo (RNP-04): la selección del cliente no es de fiar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SeleccionAsiento(string id, int pasajeros, List<int> asientos)
        {
            pasajeros = Math.Clamp(pasajeros, 1, 7);
            asientos ??= new List<int>();

            try
            {
                var vuelo = await _vuelos.VueloOperativoAsync(id);
                var aeronave = vuelo == null ? null : await _vuelos.AeronaveAsync(vuelo.aeronaveId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                var estados = await _vuelos.EstadosAsientosAsync(id);
                string? error = null;

                if (asientos.Count != pasajeros)
                {
                    error = "Falta asignar el asiento de todos los pasajeros.";
                }
                else if (asientos.Distinct().Count() != asientos.Count)
                {
                    error = "No se permite el mismo asiento para dos pasajeros.";
                }
                else if (asientos.Any(n => !aeronave.asientos.Any(a => a.numeroAsiento == n)))
                {
                    error = "Uno de los asientos no existe en la aeronave.";
                }
                else
                {
                    // Concurrencia: alguien pudo ocupar el asiento mientras el cliente decidía
                    var tomados = asientos.Where(n => estados.ContainsKey(n)).ToList();
                    if (tomados.Any())
                    {
                        var codigos = tomados.Select(n => aeronave.asientos.First(a => a.numeroAsiento == n).codigo);
                        error = (tomados.Count == 1 ? "El asiento " : "Los asientos ") + string.Join(", ", codigos)
                              + (tomados.Count == 1 ? " acaba de ser ocupado. Seleccione otro." : " acaban de ser ocupados. Seleccione otros.");
                    }
                }

                if (error != null)
                {
                    // Se redibuja el mapa con el estado real y se CONSERVA el resto de la selección
                    var conservar = Enumerable.Range(0, pasajeros)
                        .Select(i => i < asientos.Count && aeronave.asientos.Any(a => a.numeroAsiento == asientos[i]) && !estados.ContainsKey(asientos[i]) ? asientos[i] : 0)
                        .ToList();

                    TempData["Error"] = error;
                    await CargarDatosAsync(vuelo, aeronave, pasajeros, conservar);
                    return View(vuelo);
                }

                // Selección TEMPORAL (no es una reserva ni bloquea asientos): se guarda en sesión
                HttpContext.Session.SetString("res_vueloId", id);
                HttpContext.Session.SetInt32("res_pasajeros", pasajeros);
                HttpContext.Session.SetString("res_asientos", string.Join(",", asientos));
                HttpContext.Session.Remove("res_datos");

                return Redirect("/Reservas/Pasajeros");   // Pantalla 9 (siguiente paso)
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la selección de asientos del vuelo {VueloId}.", id);
                TempData["Error"] = "No se pudo validar la selección. Intente nuevamente.";
                return Redirect("/Vuelos/Disponibilidad/" + id + "?pasajeros=" + pasajeros);
            }
        }

        // Carga en ViewBag lo que necesitan _BarraVuelo y _MapaAsientos
        private async Task CargarDatosAsync(Vuelo vuelo, Aeronave aeronave, int pasajeros, List<int>? preseleccion)
        {
            var rutas = await _vuelos.RutasAsync();
            var aeropuertos = await _vuelos.AeropuertosAsync();
            var ruta = rutas[vuelo.rutaId];
            var estados = await _vuelos.EstadosAsientosAsync(vuelo._id);

            ViewBag.AeropuertoOrigen = aeropuertos[ruta.aeropuertoOrigenId];
            ViewBag.AeropuertoDestino = aeropuertos[ruta.aeropuertoDestinoId];
            ViewBag.Frecuencia = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId);
            ViewBag.Aeronave = aeronave;
            ViewBag.Estados = estados;
            ViewBag.Capacidad = aeronave.modelo.capacidadAsientos;
            ViewBag.Disponibles = Math.Max(aeronave.modelo.capacidadAsientos - estados.Count, 0);
            ViewBag.Pasajeros = pasajeros;
            ViewBag.Seleccionable = true;     // aquí los asientos verdes sí se pueden elegir
            ViewBag.Preseleccion = preseleccion ?? Enumerable.Repeat(0, pasajeros).ToList();
        }
    }
}