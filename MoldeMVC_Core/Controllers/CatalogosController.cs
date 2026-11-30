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
    // CRUD de catálogos (estilo scaffolding, todo asíncrono) con el layout compartido
    [Authorize(Roles = RolesSistema.Superusuario)]
    [AutorizarModulo("Catalogos")]
    public class CatalogosController : Controller
    {
        private readonly ILogger<CatalogosController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;

        public CatalogosController(ILogger<CatalogosController> logger, AerolineaMongoContext context, ServicioReservas servicio)
        {
            _logger = logger;
            _context = context;
            _servicio = servicio;
        }

        private IMongoCollection<Catalogo> Coleccion => _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos);

        // GET: /Catalogos
        public async Task<IActionResult> Index(string? buscar)
        {
            try
            {
                var filtro = Builders<Catalogo>.Filter.Empty;
                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var rx = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                    filtro = Builders<Catalogo>.Filter.Or(Builders<Catalogo>.Filter.Regex(x => x.tipo, rx), Builders<Catalogo>.Filter.Regex(x => x.codigo, rx), Builders<Catalogo>.Filter.Regex(x => x.descripcion, rx));
                }
                ViewBag.Buscar = buscar ?? "";
                var lista = await Coleccion.Find(filtro).SortBy(x => x.tipo).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar catálogos.");
                TempData["Error"] = "No se pudo cargar la lista. Verifique la conexión con MongoDB.";
                ViewBag.Buscar = buscar ?? "";
                return View(new List<Catalogo>());
            }
        }

        // GET: /Catalogos/Details/{id}
        public async Task<IActionResult> Details(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // GET: /Catalogos/Create
        public IActionResult Create()
        {
            return View(new Catalogo { activo = true });
        }

        // POST: /Catalogos/Create  (las validaciones de datos están en la clase Catalogo_PARTIAL mediante [MetadataType])
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Catalogo modelo)
        {
            try
            {
                ModelState.Remove("_id");      // el identificador lo genera el servidor
                modelo.tipo = (modelo.tipo ?? "").Trim(); modelo.codigo = (modelo.codigo ?? "").Trim().ToUpper(); modelo.descripcion = (modelo.descripcion ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, null);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid) return View(modelo);

                // Los catálogos no llevan idSql: se inserta directamente
                modelo._id = ObjectId.GenerateNewId().ToString();
                await Coleccion.InsertOneAsync(modelo);
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear un catálogo.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return View(modelo);
            }
        }

        // GET: /Catalogos/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Catalogos/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, Catalogo modelo)
        {
            try
            {
                var actual = await BuscarAsync(id);
                if (actual == null) return NoEncontrado();

                modelo.tipo = (modelo.tipo ?? "").Trim(); modelo.codigo = (modelo.codigo ?? "").Trim().ToUpper(); modelo.descripcion = (modelo.descripcion ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, id);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid)
                {
                    modelo._id = id;
                    return View(modelo);
                }

                // Solo se actualizan los campos editables (no se toca _id ni idSql)
                await Coleccion.UpdateOneAsync(x => x._id == id, Builders<Catalogo>.Update.Set(x => x.descripcion, modelo.descripcion).Set(x => x.activo, modelo.activo));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar un catálogo {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                modelo._id = id;
                return View(modelo);
            }
        }

        // GET: /Catalogos/Delete/{id}
        public async Task<IActionResult> Delete(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Catalogos/Delete/{id}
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
                _logger.LogError(ex, "Error al eliminar un catálogo {Id}.", id);
                TempData["Error"] = "No se pudo eliminar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // ---- Apoyo ----

        private async Task<Catalogo?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(x => x._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar un catálogo {Id}.", id);
                return null;
            }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El registro no existe.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> ValidarNegocioAsync(Catalogo m, string? idActual)
        {
            var repetido = await Coleccion.Find(x => x.tipo == m.tipo && x.codigo == m.codigo && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe ese código dentro del mismo tipo." : null;
        }

        private async Task<string?> DependenciasAsync(Catalogo item)
        {
            // Los estados y el documento del emisor son parte de las reglas del sistema: solo se desactivan
            if (item.tipo.StartsWith("Estado") || item.tipo == "DatosEmisor")
                return "No se puede eliminar un catálogo de estados; edítelo o desactívelo.";
            await Task.CompletedTask;
            return null;
        }
    }
}
