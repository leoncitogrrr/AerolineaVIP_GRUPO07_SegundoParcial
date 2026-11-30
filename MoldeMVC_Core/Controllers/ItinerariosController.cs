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
    // CRUD de itinerarios (estilo scaffolding, todo asíncrono) con el layout compartido
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Itinerarios")]
    public class ItinerariosController : Controller
    {
        private readonly ILogger<ItinerariosController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;
        private readonly ServicioVuelos _vuelosSrv;

        public ItinerariosController(ILogger<ItinerariosController> logger, AerolineaMongoContext context, ServicioReservas servicio, ServicioVuelos vuelosSrv)
        {
            _vuelosSrv = vuelosSrv;
            _logger = logger;
            _context = context;
            _servicio = servicio;
        }

        private IMongoCollection<Itinerario> Coleccion => _context.Coleccion<Itinerario>(AerolineaMongoContext.Colecciones.Itinerarios);

        // GET: /Itinerarios
        public async Task<IActionResult> Index(string? buscar)
        {
            try
            {
                var filtro = Builders<Itinerario>.Filter.Empty;
                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var rx = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                    filtro = Builders<Itinerario>.Filter.Or(Builders<Itinerario>.Filter.Regex(x => x.referencia, rx), Builders<Itinerario>.Filter.Regex(x => x.nombre, rx));
                }
                ViewBag.Buscar = buscar ?? "";
                var lista = await Coleccion.Find(filtro).SortBy(x => x.idSql).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar itinerarios.");
                TempData["Error"] = "No se pudo cargar la lista. Verifique la conexión con MongoDB.";
                ViewBag.Buscar = buscar ?? "";
                return View(new List<Itinerario>());
            }
        }

        // GET: /Itinerarios/Details/{id}
        public async Task<IActionResult> Details(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // GET: /Itinerarios/Create
        public IActionResult Create()
        {
            return View(new Itinerario { estado = "ACTIVO" });
        }

        // POST: /Itinerarios/Create  (las validaciones de datos están en la clase Itinerario_PARTIAL mediante [MetadataType])
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Itinerario modelo)
        {
            try
            {
                ModelState.Remove("_id");      // el identificador lo genera el servidor
                modelo.referencia = (modelo.referencia ?? "").Trim().ToUpper(); modelo.nombre = (modelo.nombre ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, null);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid) return View(modelo);

                await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Itinerarios, id =>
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
                _logger.LogError(ex, "Error al crear un itinerario.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return View(modelo);
            }
        }

        // GET: /Itinerarios/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Itinerarios/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, Itinerario modelo)
        {
            try
            {
                var actual = await BuscarAsync(id);
                if (actual == null) return NoEncontrado();

                modelo.referencia = (modelo.referencia ?? "").Trim().ToUpper(); modelo.nombre = (modelo.nombre ?? "").Trim();
                var error = await ValidarNegocioAsync(modelo, id);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid)
                {
                    modelo._id = id;
                    return View(modelo);
                }

                // Solo se actualizan los campos editables (no se toca _id ni idSql)
                await Coleccion.UpdateOneAsync(x => x._id == id, Builders<Itinerario>.Update.Set(x => x.referencia, modelo.referencia).Set(x => x.nombre, modelo.nombre).Set(x => x.estado, modelo.estado));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar un itinerario {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                modelo._id = id;
                return View(modelo);
            }
        }

        // GET: /Itinerarios/Delete/{id}
        public async Task<IActionResult> Delete(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Itinerarios/Delete/{id}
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
                _logger.LogError(ex, "Error al eliminar un itinerario {Id}.", id);
                TempData["Error"] = "No se pudo eliminar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }


        // ---- Tramos del itinerario (embebidos; continuidad de origen/destino y de horarios) ----

        // GET: /Itinerarios/Tramos/{id}
        public async Task<IActionResult> Tramos(string? id)
        {
            try
            {
                var it = await BuscarAsync(id);
                if (it == null) return NoEncontrado();

                var colVuelos = _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);
                var vueloIds = it.tramos.Select(t => t.vueloId).ToList();
                var vuelos = vueloIds.Count == 0 ? new List<Vuelo>() : await colVuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync();

                var hoy = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
                ViewBag.VuelosDic = vuelos.ToDictionary(v => v._id);
                ViewBag.Disponibles = await colVuelos.Find(v => v.fecha >= hoy && v.estado != "CANCELADO" && v.estado != "COMPLETADO").SortBy(v => v.fecha).Limit(200).ToListAsync();
                return View(it);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir los tramos del itinerario {Id}.", id);
                TempData["Error"] = "No se pudieron cargar los tramos. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AgregarTramo(string id, string vueloId)
        {
            try
            {
                var colVuelos = _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);
                var it = await BuscarAsync(id);
                if (it == null) return NoEncontrado();

                var vuelo = string.IsNullOrEmpty(vueloId) || !ObjectId.TryParse(vueloId, out _) ? null : await colVuelos.Find(v => v._id == vueloId).FirstOrDefaultAsync();
                if (vuelo == null) { TempData["Error"] = "Seleccione un vuelo."; return RedirectToAction(nameof(Tramos), new { id }); }
                if (it.tramos.Any(t => t.vueloId == vueloId)) { TempData["Error"] = "El vuelo ya está en el itinerario."; return RedirectToAction(nameof(Tramos), new { id }); }

                var ultimo = it.tramos.OrderBy(t => t.orden).LastOrDefault();
                if (ultimo != null)
                {
                    // Continuidad: sale del aeropuerto donde llegó el tramo anterior y después de su llegada
                    var vAnt = await colVuelos.Find(v => v._id == ultimo.vueloId).FirstAsync();
                    if (vAnt.ruta.destino.aeropuertoId != vuelo.ruta.origen.aeropuertoId)
                    {
                        TempData["Error"] = "El tramo no es continuo: debe salir del aeropuerto donde llega el tramo anterior.";
                        return RedirectToAction(nameof(Tramos), new { id });
                    }
                    var llegada = vAnt.fecha.Date.Add(TimeSpan.Parse(vAnt.frecuencia.horaLlegada));
                    var salida = vuelo.fecha.Date.Add(TimeSpan.Parse(vuelo.frecuencia.horaSalida));
                    if (salida <= llegada)
                    {
                        TempData["Error"] = "El tramo no es continuo: debe salir después de la llegada del tramo anterior.";
                        return RedirectToAction(nameof(Tramos), new { id });
                    }
                }

                // idSql del tramo: único entre todos los itinerarios (LINQ sobre los tramos embebidos)
                var maximo = await Coleccion.AsQueryable().SelectMany(i => i.tramos).Select(t => t.idSql).OrderByDescending(x => x).Take(1).ToListAsync();
                var nuevo = new TramoItinerario { idSql = (maximo.Count == 0 ? 0 : maximo[0]) + 1, orden = it.tramos.Count + 1, vueloId = vueloId };
                await Coleccion.UpdateOneAsync(i => i._id == id, Builders<Itinerario>.Update.Push(i => i.tramos, nuevo));
                TempData["Exito"] = "Tramo agregado.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al agregar un tramo al itinerario {Id}.", id);
                TempData["Error"] = "No se pudo agregar el tramo. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Tramos), new { id });
        }

        // Solo se quita el último tramo para no romper la continuidad
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuitarTramo(string id)
        {
            try
            {
                var it = await BuscarAsync(id);
                if (it == null || it.tramos.Count == 0) TempData["Error"] = "El itinerario no tiene tramos.";
                else
                {
                    var ultimo = it.tramos.OrderBy(t => t.orden).Last();
                    await Coleccion.UpdateOneAsync(i => i._id == id, Builders<Itinerario>.Update.PullFilter(i => i.tramos, t => t.idSql == ultimo.idSql));
                    TempData["Exito"] = "Tramo eliminado.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al quitar un tramo del itinerario {Id}.", id);
                TempData["Error"] = "No se pudo quitar el tramo. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Tramos), new { id });
        }

        // ---- Apoyo ----

        private async Task<Itinerario?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(x => x._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar un itinerario {Id}.", id);
                return null;
            }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El registro no existe.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> ValidarNegocioAsync(Itinerario m, string? idActual)
        {
            if (m.estado != "ACTIVO" && m.estado != "INACTIVO") return "Seleccione el estado.";
            var repetido = await Coleccion.Find(x => x.referencia == m.referencia && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un itinerario con esa referencia." : null;
        }

        private async Task<string?> DependenciasAsync(Itinerario item)
        {
            await Task.CompletedTask;
            return item.tramos.Count > 0 ? "No se puede eliminar: el itinerario tiene tramos. Quítelos primero." : null;
        }
    }
}
