using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 18: programación de vuelos (por fecha, frecuencias e itinerarios)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Vuelos")]
    public class VuelosAdminController : Controller
    {
        private readonly ILogger<VuelosAdminController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioProgramacion _programacion;

        public VuelosAdminController(ILogger<VuelosAdminController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioProgramacion programacion)
        {
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _programacion = programacion;
        }

        private string UsuarioId => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";

        private IMongoCollection<Vuelo> ColVuelos => _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);

        private static DateTime Utc(DateTime f) => ServicioProgramacion.Utc(f);

        // GET: /VuelosAdmin?tab=vuelos&desde=2026-11-30&hasta=2026-12-20&rutaId=&estado=
        public async Task<IActionResult> Index(string? tab, DateTime? desde, DateTime? hasta, string? rutaId, string? estado)
        {
            tab = tab == "frecuencias" || tab == "itinerarios" ? tab : "vuelos";
            var d = (desde ?? DateTime.Today).Date;
            var h = (hasta ?? d.AddDays(30)).Date;

            ViewBag.Tab = tab; ViewBag.Desde = d; ViewBag.Hasta = h; ViewBag.RutaId = rutaId ?? ""; ViewBag.Estado = estado ?? "";
            ViewBag.Rutas = new Dictionary<string, Ruta>();
            ViewBag.AeropuertosDic = new Dictionary<string, Aeropuerto>();
            ViewBag.Aeronaves = new Dictionary<string, Aeronave>();
            ViewBag.Itinerarios = new List<Itinerario>();
            ViewBag.Tramos = new Dictionary<string, int>();

            try
            {
                ViewBag.Rutas = await _vuelos.RutasAsync();
                ViewBag.AeropuertosDic = await _vuelos.AeropuertosAsync();
                ViewBag.Aeronaves = await _vuelos.AeronavesAsync();

                if (tab == "itinerarios")
                {
                    ViewBag.Itinerarios = await _context.Coleccion<Itinerario>(AerolineaMongoContext.Colecciones.Itinerarios).Find(FilterDefinition<Itinerario>.Empty).SortByDescending(i => i.idSql).Limit(100).ToListAsync();
                    ViewBag.Tramos = ((List<Itinerario>)ViewBag.Itinerarios).ToDictionary(i => i._id, i => i.tramos.Count);
                    return View(new List<Vuelo>());
                }
                if (tab == "frecuencias") return View(new List<Vuelo>());

                if (h < d || (h - d).TotalDays > 366)
                {
                    TempData["Error"] = "El rango de fechas no es válido (máximo 366 días y 'hasta' no puede ser anterior a 'desde').";
                    return View(new List<Vuelo>());
                }

                var filtro = Builders<Vuelo>.Filter.Gte(v => v.fecha, Utc(d)) & Builders<Vuelo>.Filter.Lte(v => v.fecha, Utc(h));
                if (!string.IsNullOrEmpty(rutaId)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.ruta.rutaId, rutaId);
                if (!string.IsNullOrEmpty(estado)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.estado, estado);

                var lista = await ColVuelos.Find(filtro).SortBy(v => v.fecha).ThenBy(v => v.idSql).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar los vuelos.");
                TempData["Error"] = "No se pudieron cargar los vuelos. Verifique la conexión con MongoDB.";
                return View(new List<Vuelo>());
            }
        }

        // POST: genera los vuelos que faltan para las frecuencias activas dentro del rango (la regla está en ServicioProgramacion)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Generar(DateTime desde, DateTime hasta)
        {
            try
            {
                var (creados, error) = await _programacion.GenerarVuelosAsync(desde, hasta, UsuarioId);
                if (error != null) TempData["Error"] = error;
                else TempData["Exito"] = creados == 0 ? "No faltaban vuelos en el rango: ya estaban generados." : "Se generaron " + creados + " vuelos.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar vuelos.");
                TempData["Error"] = "No se pudieron generar los vuelos. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Index), new { desde = desde.Date, hasta = hasta.Date });
        }

        // GET: /VuelosAdmin/Conflictos?desde=&hasta=  → superposiciones de aeronave (RF-047)
        public async Task<IActionResult> Conflictos(DateTime? desde, DateTime? hasta)
        {
            var d = (desde ?? DateTime.Today).Date;
            var h = (hasta ?? d.AddDays(30)).Date;
            ViewBag.Desde = d; ViewBag.Hasta = h;
            ViewBag.Rutas = new Dictionary<string, Ruta>();
            ViewBag.Aeronaves = new Dictionary<string, Aeronave>();
            var conflictos = new List<(Vuelo A, Vuelo B)>();

            try
            {
                conflictos = await _programacion.ConflictosAsync(d, h);
                ViewBag.Rutas = await _vuelos.RutasAsync();
                ViewBag.Aeronaves = await _vuelos.AeronavesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar conflictos de aeronave.");
                TempData["Error"] = "No se pudieron consultar los conflictos. Intente nuevamente.";
            }
            return View(conflictos);
        }

        // GET: /VuelosAdmin/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var vuelo = await BuscarAsync(id);
            if (vuelo == null) return NoEncontrado();
            await CargarEdicionAsync(vuelo);
            return View(vuelo);
        }

        // POST: cambia aeronave o estado. Las reglas RNP-01/02 y de estado las valida ServicioProgramacion.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string? aeronaveId, string estado)
        {
            try
            {
                var vuelo = await BuscarAsync(id);
                if (vuelo == null) return NoEncontrado();

                var error = await _programacion.EditarVueloAsync(id, aeronaveId, estado, UsuarioId);
                if (error == null)
                {
                    TempData["Exito"] = "Cambios guardados.";
                    return RedirectToAction(nameof(Index), new { desde = vuelo.fecha.Date, hasta = vuelo.fecha.Date.AddDays(14) });
                }

                if (vuelo.estado == "COMPLETADO")
                {
                    TempData["Error"] = error;
                    return RedirectToAction(nameof(Index));
                }

                // Se vuelve a mostrar el formulario con lo que el usuario eligió
                var nave = string.IsNullOrEmpty(aeronaveId) ? null : await _vuelos.AeronaveAsync(aeronaveId);
                vuelo.aeronave = ServicioProgramacion.Embeber(nave);
                vuelo.estado = estado;
                ModelState.AddModelError(string.Empty, error);
                await CargarEdicionAsync(vuelo);
                return View(vuelo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar el vuelo {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // ---- Apoyo ----

        private async Task CargarEdicionAsync(Vuelo vuelo)
        {
            var rutas = await _vuelos.RutasAsync();
            var aeropuertos = await _vuelos.AeropuertosAsync();
            var ruta = rutas[vuelo.rutaId];
            ViewBag.Ruta = ruta;
            ViewBag.Origen = aeropuertos[ruta.aeropuertoOrigenId];
            ViewBag.Destino = aeropuertos[ruta.aeropuertoDestinoId];
            ViewBag.Frecuencia = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId);
            ViewBag.Aeronaves = (await _vuelos.AeronavesAsync()).Values.OrderBy(a => a.matricula).ToList();
        }

        private async Task<Vuelo?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await ColVuelos.Find(v => v._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Error al buscar el vuelo {Id}.", id); return null; }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El vuelo no existe.";
            return RedirectToAction(nameof(Index));
        }
    }
}
