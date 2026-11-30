using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 19: administración de aeronaves (flota inicial de tres jets)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Aeronaves")]
    public class AeronavesController : Controller
    {
        private readonly ILogger<AeronavesController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _servicio;

        public AeronavesController(ILogger<AeronavesController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas servicio)
        {
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _servicio = servicio;
        }

        private IMongoCollection<Aeronave> Coleccion => _context.Coleccion<Aeronave>(AerolineaMongoContext.Colecciones.Aeronaves);
        private IMongoCollection<Vuelo> ColVuelos => _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);

        private static DateTime Hoy => DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);

        private async Task<long> ProximosAsync(string aeronaveId)
        {
            var hoy = Hoy;
            return await ColVuelos.CountDocumentsAsync(v => v.aeronave!.aeronaveId == aeronaveId && v.fecha >= hoy && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"));
        }

        // GET: /Aeronaves
        public async Task<IActionResult> Index()
        {
            try
            {
                var lista = await Coleccion.Find(FilterDefinition<Aeronave>.Empty).SortBy(a => a.matricula).ToListAsync();
                var proximos = new Dictionary<string, long>();
                foreach (var a in lista) proximos[a._id] = await ProximosAsync(a._id);
                ViewBag.Proximos = proximos;
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar las aeronaves.");
                TempData["Error"] = "No se pudo cargar la flota. Verifique la conexión con MongoDB.";
                ViewBag.Proximos = new Dictionary<string, long>();
                return View(new List<Aeronave>());
            }
        }

        // GET: /Aeronaves/Details/{id}  (distribución de asientos en solo lectura + próximas asignaciones)
        public async Task<IActionResult> Details(string? id)
        {
            try
            {
                var nave = await BuscarAsync(id);
                if (nave == null) return NoEncontrada();

                var hoy = Hoy;
                var vuelos = await ColVuelos.Find(v => v.aeronave!.aeronaveId == nave._id && v.fecha >= hoy).SortBy(v => v.fecha).Limit(50).ToListAsync();
                var rutas = await _vuelos.RutasAsync();
                ViewBag.Rutas = rutas;
                ViewBag.AeropuertosDic = await _vuelos.AeropuertosAsync();
                ViewBag.Vuelos = vuelos;
                ViewBag.Estados = new Dictionary<int, string>();
                ViewBag.Seleccionable = false;
                return View(nave);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la aeronave {Id}.", id);
                TempData["Error"] = "No se pudo cargar la aeronave. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: /Aeronaves/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var nave = await BuscarAsync(id);
            if (nave == null) return NoEncontrada();
            ViewBag.Proximos = await ProximosAsync(nave._id);
            return View(nave);
        }

        // POST: cambia matrícula y estado operativo (el modelo y los asientos no se editan)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string matricula, string estado)
        {
            try
            {
                var nave = await BuscarAsync(id);
                if (nave == null) return NoEncontrada();

                matricula = (matricula ?? "").Trim().ToUpper();
                nave.matricula = matricula;
                nave.estado = estado;
                ViewBag.Proximos = await ProximosAsync(nave._id);

                if (matricula.Length < 1 || matricula.Length > 15)
                    ModelState.AddModelError("matricula", "La matrícula debe tener entre 1 y 15 caracteres.");
                else if (await Coleccion.Find(a => a.matricula == matricula && a._id != id).AnyAsync())
                    ModelState.AddModelError("matricula", "La matrícula ya está registrada.");
                if (estado != "DISPONIBLE" && estado != "NO_DISPONIBLE")
                    ModelState.AddModelError("estado", "Seleccione el estado operativo.");
                if (!ModelState.IsValid) return View(nave);

                await Coleccion.UpdateOneAsync(a => a._id == id, Builders<Aeronave>.Update.Set(a => a.matricula, matricula).Set(a => a.estado, estado));

                var proximos = (long)ViewBag.Proximos;
                if (estado == "NO_DISPONIBLE" && proximos > 0)
                    TempData["Error"] = "La aeronave tiene " + proximos + " vuelos asignados próximamente. Revise la programación.";
                else
                    TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar la aeronave {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: /Aeronaves/Create  (la flota inicial son tres jets: crear más requiere aprobación, solo el Superusuario)
        [Authorize(Roles = RolesSistema.Superusuario)]
        public async Task<IActionResult> Create()
        {
            ViewBag.Modelos = await ModelosAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesSistema.Superusuario)]
        public async Task<IActionResult> Create(string matricula, int modeloId, string estado)
        {
            try
            {
                matricula = (matricula ?? "").Trim().ToUpper();
                var modelos = await ModelosAsync();
                var plantilla = await Coleccion.Find(a => a.modelo.idSql == modeloId).FirstOrDefaultAsync();

                if (matricula.Length < 1 || matricula.Length > 15) ModelState.AddModelError("matricula", "La matrícula debe tener entre 1 y 15 caracteres.");
                else if (await Coleccion.Find(a => a.matricula == matricula).AnyAsync()) ModelState.AddModelError("matricula", "La matrícula ya está registrada.");
                if (plantilla == null) ModelState.AddModelError("modeloId", "Seleccione un modelo existente.");
                if (estado != "DISPONIBLE" && estado != "NO_DISPONIBLE") ModelState.AddModelError("estado", "Seleccione el estado operativo.");

                if (!ModelState.IsValid)
                {
                    ViewBag.Modelos = modelos;
                    return View();
                }

                // La nueva aeronave copia el modelo y la distribución de asientos de otra del mismo modelo
                await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Aeronaves, idSql => new Aeronave
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = idSql,
                    matricula = matricula,
                    estado = estado,
                    modelo = plantilla!.modelo,
                    asientos = plantilla.asientos
                });
                TempData["Exito"] = "Aeronave creada.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la aeronave.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                ViewBag.Modelos = await ModelosAsync();
                return View();
            }
        }

        // ---- Apoyo ----

        private async Task<List<ModeloAeronave>> ModelosAsync()
        {
            var todas = await Coleccion.Find(FilterDefinition<Aeronave>.Empty).ToListAsync();
            return todas.Select(a => a.modelo).GroupBy(m => m.idSql).Select(g => g.First()).ToList();
        }

        private async Task<Aeronave?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(a => a._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Error al buscar la aeronave {Id}.", id); return null; }
        }

        private IActionResult NoEncontrada()
        {
            TempData["Error"] = "La aeronave no existe.";
            return RedirectToAction(nameof(Index));
        }
    }
}
