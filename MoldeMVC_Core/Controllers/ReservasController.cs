using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Flujo de reserva: Pantalla 8 (asientos), 9 (pasajeros), 10 (confirmar), 13 (mis reservas) y 14 (gestionar).
    // El controlador solo recibe, llama a los servicios y elige la vista: las reglas viven en ServicioSeleccion y ServicioReservas.
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class ReservasController : Controller
    {
        private readonly ILogger<ReservasController> _logger;
        private readonly ServicioSeleccion _seleccion;
        private readonly ServicioReservas _reservas;

        public ReservasController(ILogger<ReservasController> logger, ServicioSeleccion seleccion, ServicioReservas reservas)
        {
            _logger = logger;
            _seleccion = seleccion;
            _reservas = reservas;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private bool EsCounter => User.IsInRole(RolesSistema.Counter);

        // ================= PANTALLA 8: SELECCIÓN DE ASIENTO =================
        // GET: /Reservas/SeleccionAsiento/{id}?pasajeros=2
        public async Task<IActionResult> SeleccionAsiento(string id, int pasajeros = 1)
        {
            pasajeros = Math.Clamp(pasajeros, 1, PoliticasAerolinea.MaximoPasajeros);   // RN-03

            try
            {
                var (vuelo, aeronave, error) = await _seleccion.VueloVendibleAsync(id);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = error;
                    return RedirectToAction("Buscar", "Vuelos");
                }

                var datos = await _seleccion.DatosMapaAsync(vuelo, aeronave, pasajeros, null);
                var sinCupo = ServicioSeleccion.MensajeSinCupo((int)datos["Disponibles"], pasajeros);
                if (sinCupo != null)
                {
                    TempData["Error"] = sinCupo;
                    return Redirect("/Vuelos/Disponibilidad/" + id + "?pasajeros=" + pasajeros);
                }

                ViewData.Cargar(datos);
                return View(vuelo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la selección de asientos del vuelo {VueloId}.", id);
                TempData["Error"] = "No se pudo cargar la selección de asientos. Intente nuevamente.";
                return RedirectToAction("Buscar", "Vuelos");
            }
        }

        // POST: el servidor REVALIDA todo (RNP-04): la selección del cliente no es de fiar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SeleccionAsiento(string id, int pasajeros, List<int> asientos)
        {
            pasajeros = Math.Clamp(pasajeros, 1, PoliticasAerolinea.MaximoPasajeros);
            asientos ??= new List<int>();

            try
            {
                var (vuelo, aeronave, errorVuelo) = await _seleccion.VueloVendibleAsync(id);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = errorVuelo;
                    return RedirectToAction("Buscar", "Vuelos");
                }

                var (error, conservar) = await _seleccion.ValidarSeleccionAsync(vuelo, aeronave, pasajeros, asientos);
                if (error != null)
                {
                    // Se redibuja el mapa con el estado real y se CONSERVA el resto de la selección
                    TempData["Error"] = error;
                    ViewData.Cargar(await _seleccion.DatosMapaAsync(vuelo, aeronave, pasajeros, conservar));
                    return View(vuelo);
                }

                // Selección TEMPORAL (no es una reserva ni bloquea asientos): se guarda en sesión
                BorradorReserva.GuardarSeleccion(HttpContext.Session, id, pasajeros, asientos);
                return Redirect("/Reservas/Pasajeros");   // Pantalla 9
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la selección de asientos del vuelo {VueloId}.", id);
                TempData["Error"] = "No se pudo validar la selección. Intente nuevamente.";
                return Redirect("/Vuelos/Disponibilidad/" + id + "?pasajeros=" + pasajeros);
            }
        }

        // ================= PANTALLA 9: DATOS DE LOS PASAJEROS =================
        // GET: /Reservas/Pasajeros
        public async Task<IActionResult> Pasajeros()
        {
            var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(HttpContext.Session);
            if (vueloId == null)
            {
                TempData["Error"] = "Primero busque un vuelo y seleccione sus asientos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var (vuelo, aeronave, _) = await _seleccion.VueloVendibleAsync(vueloId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                ViewData.Cargar(await _seleccion.DatosPasajerosAsync(vuelo, aeronave, cantidad, asientos));
                return View(BorradorReserva.LeerPasajeros(HttpContext.Session, cantidad) ?? BorradorReserva.PasajerosIniciales(cantidad));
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
            var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(HttpContext.Session);
            if (vueloId == null || pasajeros == null || pasajeros.Count != cantidad)
            {
                TempData["Error"] = "La selección de asientos ya no es válida. Vuelva a seleccionarlos.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            // El identificador lo genera el servidor: no se valida lo que no llena el usuario
            for (int k = 0; k < pasajeros.Count; k++) ModelState.Remove("pasajeros[" + k + "]._id");

            try
            {
                var (vuelo, aeronave, _) = await _seleccion.VueloVendibleAsync(vueloId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                foreach (var e in await _seleccion.ValidarPasajerosAsync(pasajeros, vueloId))
                    ModelState.AddModelError(e.Campo, e.Mensaje);

                if (!ModelState.IsValid)
                {
                    ViewData.Cargar(await _seleccion.DatosPasajerosAsync(vuelo, aeronave, cantidad, asientos));
                    return View(pasajeros);
                }

                BorradorReserva.GuardarPasajeros(HttpContext.Session, pasajeros);
                TempData["Exito"] = "Datos de los pasajeros guardados.";
                return Redirect("/Reservas/Confirmar");   // Pantalla 10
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
            var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(HttpContext.Session);
            var pasajeros = BorradorReserva.LeerPasajeros(HttpContext.Session, cantidad);
            if (vueloId == null || pasajeros == null)
            {
                TempData["Error"] = "Primero seleccione los asientos y complete los datos de los pasajeros.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var (vuelo, aeronave, _) = await _seleccion.VueloVendibleAsync(vueloId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                await CargarConfirmacionAsync(vuelo, aeronave, cantidad, asientos, pasajeros);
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
            var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(HttpContext.Session);
            var pasajeros = BorradorReserva.LeerPasajeros(HttpContext.Session, cantidad);
            if (vueloId == null || pasajeros == null)
            {
                TempData["Error"] = "La selección ya no es válida. Vuelva a iniciar la reserva.";
                return RedirectToAction("Buscar", "Vuelos");
            }

            try
            {
                var (vuelo, aeronave, _) = await _seleccion.VueloVendibleAsync(vueloId);
                if (vuelo == null || aeronave == null)
                {
                    TempData["Error"] = "El vuelo seleccionado ya no está disponible.";
                    return RedirectToAction("Buscar", "Vuelos");
                }

                if (!aceptaCondiciones)
                {
                    ModelState.AddModelError("aceptaCondiciones", "Debe aceptar las condiciones de la reserva.");
                    await CargarConfirmacionAsync(vuelo, aeronave, cantidad, asientos, pasajeros);
                    return View(vuelo);
                }

                var clave = BorradorReserva.ClaveIdempotencia(HttpContext.Session);
                var (reserva, _) = await _reservas.CrearReservaDeVueloAsync(UsuarioId, vuelo, aeronave, asientos, pasajeros, clave, !EsCounter);

                BorradorReserva.LimpiarTodo(HttpContext.Session);   // la reserva ya existe: se limpia la selección temporal
                TempData["Exito"] = "Reserva " + reserva.codigoReserva + " creada. Tiene 24 horas para pagarla.";
                return Redirect("/Compras/Pagar/" + reserva._id);   // Pantalla 11
            }
            catch (AsientoNoDisponibleException ex)
            {
                // Otra persona ganó el asiento: se vuelve al mapa con el estado actualizado
                _logger.LogInformation("Conflicto de asiento al confirmar: {Mensaje}", ex.Message);
                BorradorReserva.LimpiarPasajeros(HttpContext.Session);
                BorradorReserva.QuitarClave(HttpContext.Session);
                TempData["Error"] = ex.Message;
                return Redirect("/Reservas/SeleccionAsiento/" + vueloId + "?pasajeros=" + cantidad);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;      // regla de negocio (reserva duplicada, vuelo inexistente...)
                return RedirectToAction("MisReservas");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la reserva del vuelo {VueloId}.", vueloId);
                TempData["Error"] = "No se pudo crear la reserva. Intente nuevamente.";
                return RedirectToAction("Confirmar");
            }
        }

        private async Task CargarConfirmacionAsync(Vuelo vuelo, Aeronave aeronave, int cantidad, List<int> asientos, List<Pasajero> pasajeros)
        {
            ViewData.Cargar(await _seleccion.DatosPasajerosAsync(vuelo, aeronave, cantidad, asientos));
            ViewData.Cargar(await _seleccion.DatosResumenAsync(vuelo, cantidad));
            ViewData["ListaPasajeros"] = pasajeros;
        }

        // ================= PANTALLA 13: MIS RESERVAS =================
        // GET: /Reservas/MisReservas?estado=PENDIENTE
        public async Task<IActionResult> MisReservas(string? estado)
        {
            try
            {
                var lista = await _reservas.ListarDelUsuarioAsync(UsuarioId, estado);
                ViewData.Cargar(await _reservas.ContextoAsync(lista));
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
                var reserva = await _reservas.ReservaPermitidaAsync(id, UsuarioId, EsCounter);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas");
                }

                ViewData.Cargar(await _reservas.DatosGestionAsync(reserva));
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
                var reserva = await _reservas.ReservaPermitidaAsync(id, UsuarioId, EsCounter);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas");
                }

                var resultado = await _reservas.CancelarAsync(id, UsuarioId);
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
    }
}
