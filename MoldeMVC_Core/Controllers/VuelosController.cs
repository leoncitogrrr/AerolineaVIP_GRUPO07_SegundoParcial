using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using MongoDB.Bson;

namespace MoldeMVC_Core.Controllers
{
    // Pantallas 5 y 6 (y luego la 7): requieren iniciar sesión
    [Authorize]
    public class VuelosController : Controller
    {
        private readonly ILogger<VuelosController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioDestinos _destinos;
        private readonly ServicioVuelos _vuelos;

        public VuelosController(ILogger<VuelosController> logger, AerolineaMongoContext context,
                                ServicioDestinos destinos, ServicioVuelos vuelos)
        {
            _logger = logger;
            _context = context;
            _destinos = destinos;
            _vuelos = vuelos;
        }

        // GET: /Vuelos/Buscar  (Pantalla 5)
        public async Task<IActionResult> Buscar(string? origen, string? destino, string? fecha, int? pasajeros)
        {
            // Se conservan los valores si se vuelve desde una validación fallida
            ViewBag.Origen = string.IsNullOrWhiteSpace(origen) ? "UIO" : origen;
            ViewBag.Destino = destino ?? "";
            ViewBag.Fecha = fecha ?? "";
            ViewBag.Pasajeros = pasajeros ?? 1;
            ViewBag.Aeropuertos = new List<Aeropuerto>();
            ViewBag.Destinos = new List<Destino>();
            ViewBag.Panel = new List<Destino>();

            try
            {
                ViewBag.Aeropuertos = await _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos)
                    .Find(a => a.activo).SortBy(a => a.localidad).ToListAsync();
                ViewBag.Destinos = await _destinos.DestinosDesdeAsync((string)ViewBag.Origen);
                ViewBag.Panel = await _destinos.DestinosDesdeAsync("UIO");   // panel "Días de operación"
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar la búsqueda de vuelos.");
                TempData["Error"] = "No se pudieron cargar los aeropuertos. Verifique la conexión con MongoDB.";
            }

            return View();
        }

        // GET: /Vuelos/Resultados?origen=UIO&destino=GYE&fecha=2026-12-01&pasajeros=2  (Pantalla 6)
        public async Task<IActionResult> Resultados(string? origen, string? destino, DateTime? fecha, int? pasajeros, string? horario)
        {
            // ---- Validaciones del servidor (se repiten las del cliente) ----
            string? error = null;
            if (string.IsNullOrWhiteSpace(origen) || string.IsNullOrWhiteSpace(destino) || fecha == null || pasajeros == null)
                error = "Complete los campos marcados con *.";
            else if (origen == destino)
                error = "El origen y el destino deben ser distintos.";
            else if (fecha.Value.Date < DateTime.Today)
                error = "La fecha no puede ser anterior a hoy.";
            else if (pasajeros < 1 || pasajeros > 7)
                error = "La cantidad de pasajeros debe estar entre 1 y 7.";

            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Buscar), new { origen, destino, fecha = fecha?.ToString("yyyy-MM-dd"), pasajeros });
            }

            try
            {
                // Ruta admitida (tabla de rutas activas, directa o con escala)
                var destinosValidos = await _destinos.DestinosDesdeAsync(origen!);
                var infoDestino = destinosValidos.FirstOrDefault(d => d.Codigo == destino);
                if (infoDestino == null)
                {
                    TempData["Error"] = "No hay una ruta entre los aeropuertos seleccionados.";
                    return RedirectToAction(nameof(Buscar), new { origen, destino, fecha = fecha!.Value.ToString("yyyy-MM-dd"), pasajeros });
                }

                // Datos de referencia (pocos documentos: 4 aeropuertos, 6 rutas, 3 aeronaves)
                var rutas = await _vuelos.RutasAsync();
                var aeropuertos = await _vuelos.AeropuertosAsync();
                var aeronaves = await _vuelos.AeronavesAsync();

                // Vuelos de ese día (la fecha se guarda a las 00:00 UTC)
                var fechaUtc = DateTime.SpecifyKind(fecha!.Value.Date, DateTimeKind.Utc);
                var vuelosDia = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos)
                    .Find(v => v.fecha == fechaUtc && v.estado != "COMPLETADO")
                    .ToListAsync();

                // Funciones de apoyo para leer la ruta de cada vuelo
                string IataOrigen(Vuelo v) => aeropuertos[rutas[v.rutaId].aeropuertoOrigenId].codigoIATA;
                string IataDestino(Vuelo v) => aeropuertos[rutas[v.rutaId].aeropuertoDestinoId].codigoIATA;
                FrecuenciaRuta Frec(Vuelo v) => rutas[v.rutaId].frecuencias.First(f => f.idSql == v.frecuenciaId);

                // Filtro de horario opcional: Mañana (antes de 12:00), Tarde (12:00-18:59), Noche (19:00 en adelante)
                bool PasaHorario(Vuelo v)
                {
                    if (string.IsNullOrEmpty(horario) || horario == "Todos") return true;
                    int hora = int.Parse(Frec(v).horaSalida.Substring(0, 2));
                    return horario switch
                    {
                        "Mañana" => hora < 12,
                        "Tarde" => hora >= 12 && hora < 19,
                        "Noche" => hora >= 19,
                        _ => true
                    };
                }

                // Vuelos directos
                var directos = vuelosDia
                    .Where(v => IataOrigen(v) == origen && IataDestino(v) == destino && PasaHorario(v))
                    .OrderBy(v => Frec(v).horaSalida)
                    .ToList();

                // Itinerarios con una escala: el tramo 2 sale desde donde llega el 1 y después de su llegada
                var conexiones = new List<(Vuelo T1, Vuelo T2)>();
                var vendibles = vuelosDia.Where(v => v.estado != "CANCELADO").ToList();
                foreach (var t1 in vendibles.Where(v => IataOrigen(v) == origen && IataDestino(v) != destino && PasaHorario(v)))
                {
                    foreach (var t2 in vendibles.Where(v => IataOrigen(v) == IataDestino(t1)
                                                         && IataDestino(v) == destino
                                                         && string.CompareOrdinal(Frec(v).horaSalida, Frec(t1).horaLlegada) >= 0))
                    {
                        conexiones.Add((t1, t2));
                    }
                }

                // Asientos ocupados de todos los vuelos mostrados
                var idsMostrados = directos.Select(v => v._id)
                    .Concat(conexiones.SelectMany(c => new[] { c.T1._id, c.T2._id }));
                var ocupados = await _vuelos.OcupadosPorVueloAsync(idsMostrados);

                // Información: si ese día la ruta no opera (no se inventan vuelos)
                int diaSemana = fecha.Value.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.Value.DayOfWeek;
                if (!infoDestino.Dias.Contains(diaSemana))
                {
                    ViewBag.Informacion = "La ruta " + origen + " → " + destino + " opera: " + infoDestino.DiasTexto.ToLower() + ". Elija otra fecha.";
                }

                // Datos para la vista (el modelo de la vista es la lista de entidades Vuelo)
                ViewBag.Rutas = rutas;
                ViewBag.AeropuertosDic = aeropuertos;
                ViewBag.Aeronaves = aeronaves;
                ViewBag.Ocupados = ocupados;
                ViewBag.Conexiones = conexiones;
                ViewBag.Origen = origen;
                ViewBag.Destino = destino;
                ViewBag.OrigenTexto = aeropuertos.Values.First(a => a.codigoIATA == origen).localidad;
                ViewBag.DestinoTexto = aeropuertos.Values.First(a => a.codigoIATA == destino).localidad;
                ViewBag.Fecha = fecha.Value;
                ViewBag.Pasajeros = pasajeros!.Value;
                ViewBag.Horario = horario ?? "Todos";

                return View(directos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar vuelos {Origen}-{Destino} {Fecha}.", origen, destino, fecha);
                TempData["Error"] = "No se pudo consultar los vuelos. Intente nuevamente.";
                return RedirectToAction(nameof(Buscar), new { origen, destino, fecha = fecha?.ToString("yyyy-MM-dd"), pasajeros });
            }
        }

        // GET: /Vuelos/Disponibilidad/{id}?pasajeros=2  (Pantalla 7: solo consulta, acceso público)
        public async Task<IActionResult> Disponibilidad(string id, int pasajeros = 1)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _))
            {
                TempData["Error"] = "El vuelo seleccionado no está disponible.";
                return RedirectToAction(nameof(Buscar));
            }
            if (pasajeros < 1 || pasajeros > 7) pasajeros = 1;

            try
            {
                var vuelo = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos)
                    .Find(v => v._id == id).FirstOrDefaultAsync();

                // Solo vuelos operativos (PROGRAMADO o CONFIRMADO)
                if (vuelo == null || (vuelo.estado != "PROGRAMADO" && vuelo.estado != "CONFIRMADO"))
                {
                    TempData["Error"] = "El vuelo seleccionado no está disponible.";
                    return RedirectToAction(nameof(Buscar));
                }

                var rutas = await _vuelos.RutasAsync();
                var aeropuertos = await _vuelos.AeropuertosAsync();
                var ruta = rutas[vuelo.rutaId];

                Aeronave? aeronave = null;
                if (vuelo.aeronaveId != null)
                {
                    aeronave = await _context.Coleccion<Aeronave>(AerolineaMongoContext.Colecciones.Aeronaves)
                        .Find(a => a._id == vuelo.aeronaveId).FirstOrDefaultAsync();
                }

                // Asientos que ocupan inventario: CONFIRMADA = ocupado (rojo), PENDIENTE = reservado (morado)
                var asignaciones = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                    .Find(a => a.vueloId == id && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA"))
                    .ToListAsync();

                var estados = new Dictionary<int, string>();
                foreach (var a in asignaciones)
                {
                    estados[a.numeroAsiento] = a.estado == "CONFIRMADA" ? "OCUPADO" : "RESERVADO";
                }

                int capacidad = aeronave?.modelo.capacidadAsientos ?? 0;

                ViewBag.AeropuertoOrigen = aeropuertos[ruta.aeropuertoOrigenId];
                ViewBag.AeropuertoDestino = aeropuertos[ruta.aeropuertoDestinoId];
                ViewBag.Frecuencia = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId);
                ViewBag.Aeronave = aeronave;
                ViewBag.Estados = estados;
                ViewBag.Capacidad = capacidad;
                ViewBag.Reservados = estados.Values.Count(e => e == "RESERVADO");
                ViewBag.Ocupados = estados.Values.Count(e => e == "OCUPADO");
                ViewBag.Disponibles = Math.Max(capacidad - estados.Count, 0);
                ViewBag.Pasajeros = pasajeros;
                ViewBag.Corte = DateTime.Now;
                ViewBag.Seleccionable = false;      // en esta pantalla los asientos solo se consultan

                return View(vuelo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar la disponibilidad del vuelo {VueloId}.", id);
                TempData["Error"] = "No se pudo consultar la disponibilidad. Intente nuevamente.";
                return RedirectToAction(nameof(Buscar));
            }
        }
    }
}