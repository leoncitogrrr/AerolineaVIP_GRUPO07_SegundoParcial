using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // CRUD de aeropuertos (estilo scaffolding, todo asíncrono) con el layout compartido
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Aeropuertos")]
    public class AeropuertosController : Controller
    {
        private readonly ILogger<AeropuertosController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;

        public AeropuertosController(ILogger<AeropuertosController> logger, AerolineaMongoContext context, ServicioReservas servicio)
        {
            _logger = logger;
            _context = context;
            _servicio = servicio;
        }

        private IMongoCollection<Aeropuerto> Coleccion => _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos);

        // GET: /Aeropuertos
        public async Task<IActionResult> Index(string? buscar)
        {
            try
            {
                var filtro = Builders<Aeropuerto>.Filter.Empty;
                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var rx = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                    filtro = Builders<Aeropuerto>.Filter.Or(Builders<Aeropuerto>.Filter.Regex(x => x.codigoIATA, rx), Builders<Aeropuerto>.Filter.Regex(x => x.nombre, rx), Builders<Aeropuerto>.Filter.Regex(x => x.localidad, rx));
                }
                ViewBag.Buscar = buscar ?? "";
                var lista = await Coleccion.Find(filtro).SortBy(x => x.codigoIATA).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar aeropuertos.");
                TempData["Error"] = "No se pudo cargar la lista. Verifique la conexión con MongoDB.";
                ViewBag.Buscar = buscar ?? "";
                return View(new List<Aeropuerto>());
            }
        }

        // GET: /Aeropuertos/Details/{id}
        public async Task<IActionResult> Details(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // GET: /Aeropuertos/Create
        public IActionResult Create()
        {
            return View(new Aeropuerto { activo = true });
        }

        // POST: /Aeropuertos/Create  (las validaciones de datos están en la clase Aeropuerto_PARTIAL mediante [MetadataType])
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Aeropuerto modelo)
        {
            try
            {
                ModelState.Remove("_id");      // el identificador lo genera el servidor
                modelo.codigoIATA = (modelo.codigoIATA ?? "").Trim().ToUpper(); modelo.nombre = (modelo.nombre ?? "").Trim(); modelo.localidad = (modelo.localidad ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, null);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid) return View(modelo);

                await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Aeropuertos, id =>
                {
                    modelo._id = ObjectId.GenerateNewId().ToString();
                    modelo.idSql = id;
                    return modelo;
                });
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear un aeropuerto.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return View(modelo);
            }
        }

        // GET: /Aeropuertos/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Aeropuertos/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, Aeropuerto modelo)
        {
            try
            {
                var actual = await BuscarAsync(id);
                if (actual == null) return NoEncontrado();

                modelo.codigoIATA = (modelo.codigoIATA ?? "").Trim().ToUpper(); modelo.nombre = (modelo.nombre ?? "").Trim(); modelo.localidad = (modelo.localidad ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, id);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid)
                {
                    modelo._id = id;
                    return View(modelo);
                }

                // Solo se actualizan los campos editables (no se toca _id ni idSql)
                await Coleccion.UpdateOneAsync(x => x._id == id, Builders<Aeropuerto>.Update.Set(x => x.codigoIATA, modelo.codigoIATA).Set(x => x.nombre, modelo.nombre).Set(x => x.localidad, modelo.localidad).Set(x => x.activo, modelo.activo));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar un aeropuerto {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                modelo._id = id;
                return View(modelo);
            }
        }

        // GET: /Aeropuertos/Delete/{id}
        public async Task<IActionResult> Delete(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Aeropuertos/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            try
            {
                var item = await BuscarAsync(id);
                if (item == null) return NoEncontrado();

                // Integridad referencial (en Mongo no hay llaves foráneas: se valida aquí)
                var bloqueo = await DependenciasAsync(item);
                if (bloqueo != null)
                {
                    TempData["Error"] = bloqueo;
                    return RedirectToAction(nameof(Index));
                }

                await Coleccion.DeleteOneAsync(x => x._id == id);
                TempData["Exito"] = "Registro eliminado.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar un aeropuerto {Id}.", id);
                TempData["Error"] = "No se pudo eliminar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // ---- Apoyo ----

        private async Task<Aeropuerto?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(x => x._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar un aeropuerto {Id}.", id);
                return null;
            }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El registro no existe.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> ValidarNegocioAsync(Aeropuerto m, string? idActual)
        {
            // El código IATA no se puede repetir
            var repetido = await Coleccion.Find(x => x.codigoIATA == m.codigoIATA && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un aeropuerto con ese código IATA." : null;
        }

        private async Task<string?> DependenciasAsync(Aeropuerto item)
        {
            // No se elimina un aeropuerto usado por alguna ruta
            var usado = await _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas)
                .Find(r => r.origen.aeropuertoId == item._id || r.destino.aeropuertoId == item._id).AnyAsync();
            return usado ? "No se puede eliminar: el aeropuerto tiene rutas asociadas." : null;
        }
    }
}
