using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Text.RegularExpressions;

namespace MoldeMVC_Core.Controllers
{
    // CRUD de rutas y de sus frecuencias semanales (las frecuencias van embebidas en la ruta)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Rutas")]
    public class RutasController : Controller
    {
        private readonly ILogger<RutasController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;
        private readonly ServicioVuelos _vuelos;

        public RutasController(ILogger<RutasController> logger, AerolineaMongoContext context, ServicioReservas servicio, ServicioVuelos vuelos)
        {
            _logger = logger;
            _context = context;
            _servicio = servicio;
            _vuelos = vuelos;
        }

        private IMongoCollection<Ruta> Coleccion => _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas);

        private async Task CargarListasAsync()
        {
            ViewBag.AeropuertosDic = await _vuelos.AeropuertosAsync();
            ViewBag.Aeropuertos = (await _vuelos.AeropuertosAsync()).Values.Where(a => a.activo).OrderBy(a => a.localidad).ToList();
        }

        // GET: /Rutas
        public async Task<IActionResult> Index()
        {
            try
            {
                await CargarListasAsync();
                var lista = await Coleccion.Find(FilterDefinition<Ruta>.Empty).SortBy(r => r.idSql).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar las rutas.");
                TempData["Error"] = "No se pudo cargar la lista. Verifique la conexión con MongoDB.";
                ViewBag.AeropuertosDic = new Dictionary<string, Aeropuerto>();
                return View(new List<Ruta>());
            }
        }

        // GET: /Rutas/Details/{id}  (incluye la gestión de frecuencias)
        public async Task<IActionResult> Details(string? id)
        {
            var ruta = await BuscarAsync(id);
            if (ruta == null) return NoEncontrada();
            await CargarListasAsync();
            return View(ruta);
        }

        public async Task<IActionResult> Create()
        {
            await CargarListasAsync();
            return View(new Ruta { activa = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string aeropuertoOrigenId, string aeropuertoDestinoId, decimal tarifaReferencial, bool activa)
        {
            var modelo = new Ruta { tarifaReferencial = tarifaReferencial, activa = activa };
            try
            {
                var error = await ValidarAsync(aeropuertoOrigenId, aeropuertoDestinoId, tarifaReferencial, null);
                if (error == null)
                {
                    // Origen y destino se copian dentro de la ruta (documento embebido)
                    var aeros = await _vuelos.AeropuertosAsync();
                    modelo.origen = Embeber(aeros[aeropuertoOrigenId]);
                    modelo.destino = Embeber(aeros[aeropuertoDestinoId]);
                }
                if (error != null)
                {
                    ModelState.AddModelError(string.Empty, error);
                    await CargarListasAsync();
                    return View(modelo);
                }

                await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Rutas, idSql =>
                {
                    modelo._id = ObjectId.GenerateNewId().ToString();
                    modelo.idSql = idSql;
                    return modelo;
                });
                TempData["Exito"] = "Ruta creada. Agregue ahora sus frecuencias.";
                return RedirectToAction(nameof(Details), new { id = modelo._id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la ruta.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                await CargarListasAsync();
                return View(modelo);
            }
        }

        public async Task<IActionResult> Edit(string? id)
        {
            var ruta = await BuscarAsync(id);
            if (ruta == null) return NoEncontrada();
            await CargarListasAsync();
            return View(ruta);
        }

        // Solo se edita la tarifa y si está activa (origen/destino definen la ruta)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, decimal tarifaReferencial, bool activa)
        {
            try
            {
                var ruta = await BuscarAsync(id);
                if (ruta == null) return NoEncontrada();

                ruta.tarifaReferencial = tarifaReferencial;
                ruta.activa = activa;
                if (tarifaReferencial <= 0 || tarifaReferencial > 100000)
                {
                    ModelState.AddModelError(string.Empty, "La tarifa debe ser mayor que 0 y no superar 100000.");
                    await CargarListasAsync();
                    return View(ruta);
                }

                await Coleccion.UpdateOneAsync(r => r._id == id, Builders<Ruta>.Update.Set(r => r.tarifaReferencial, tarifaReferencial).Set(r => r.activa, activa));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar la ruta {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        public async Task<IActionResult> Delete(string? id)
        {
            var ruta = await BuscarAsync(id);
            if (ruta == null) return NoEncontrada();
            await CargarListasAsync();
            return View(ruta);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            try
            {
                var ruta = await BuscarAsync(id);
                if (ruta == null) return NoEncontrada();

                if (await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => v.ruta.rutaId == id).AnyAsync())
                {
                    TempData["Error"] = "No se puede eliminar: la ruta tiene vuelos asociados. Puede desactivarla.";
                    return RedirectToAction(nameof(Index));
                }
                await Coleccion.DeleteOneAsync(r => r._id == id);
                TempData["Exito"] = "Registro eliminado.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar la ruta {Id}.", id);
                TempData["Error"] = "No se pudo eliminar. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Index));
        }

        // ---- Frecuencias ----

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AgregarFrecuencia(string id, int diaSemana, string horaSalida, string horaLlegada)
        {
            try
            {
                var ruta = await BuscarAsync(id);
                if (ruta == null) return NoEncontrada();

                var formato = new Regex(@"^([01]\d|2[0-3]):[0-5]\d$");
                if (diaSemana < 1 || diaSemana > 7) TempData["Error"] = "Seleccione un día de la semana.";
                else if (!formato.IsMatch(horaSalida ?? "") || !formato.IsMatch(horaLlegada ?? "")) TempData["Error"] = "Las horas deben tener el formato HH:mm.";
                else if (string.CompareOrdinal(horaLlegada, horaSalida) <= 0) TempData["Error"] = "La hora de llegada debe ser posterior a la de salida.";
                else if (ruta.frecuencias.Any(f => f.diaSemana == diaSemana && f.horaSalida.StartsWith(horaSalida!)))
                    TempData["Error"] = "Ya existe una frecuencia para ese día y hora de salida.";
                else
                {
                    // idSql de frecuencia: único entre todas las rutas
                    var todas = await Coleccion.Find(FilterDefinition<Ruta>.Empty).ToListAsync();
                    int siguiente = todas.SelectMany(r => r.frecuencias).Select(f => f.idSql).DefaultIfEmpty(0).Max() + 1;
                    var nueva = new FrecuenciaRuta { idSql = siguiente, diaSemana = diaSemana, horaSalida = horaSalida + ":00", horaLlegada = horaLlegada + ":00", activa = true };
                    await Coleccion.UpdateOneAsync(r => r._id == id, Builders<Ruta>.Update.Push(r => r.frecuencias, nueva));
                    TempData["Exito"] = "Frecuencia agregada.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al agregar una frecuencia a la ruta {Id}.", id);
                TempData["Error"] = "No se pudo guardar la frecuencia. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuitarFrecuencia(string id, int frecuenciaId)
        {
            try
            {
                if (await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => v.frecuencia.idSql == frecuenciaId).AnyAsync())
                {
                    TempData["Error"] = "No se puede quitar: la frecuencia ya tiene vuelos generados. Puede desactivarla.";
                }
                else
                {
                    await Coleccion.UpdateOneAsync(r => r._id == id, Builders<Ruta>.Update.PullFilter(r => r.frecuencias, f => f.idSql == frecuenciaId));
                    TempData["Exito"] = "Frecuencia eliminada.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al quitar la frecuencia {Frecuencia}.", frecuenciaId);
                TempData["Error"] = "No se pudo quitar la frecuencia. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        // Activa/desactiva una frecuencia (no genera vuelos nuevos si está inactiva)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarFrecuencia(string id, int frecuenciaId, bool activa)
        {
            try
            {
                await Coleccion.UpdateOneAsync(r => r._id == id && r.frecuencias.Any(f => f.idSql == frecuenciaId),
                    Builders<Ruta>.Update.Set("frecuencias.$.activa", activa));
                TempData["Exito"] = "Cambios guardados.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar la frecuencia {Frecuencia}.", frecuenciaId);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---- Apoyo ----

        private async Task<Ruta?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(r => r._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Error al buscar la ruta {Id}.", id); return null; }
        }

        private IActionResult NoEncontrada()
        {
            TempData["Error"] = "La ruta no existe.";
            return RedirectToAction(nameof(Index));
        }

        private static AeropuertoEmb Embeber(Aeropuerto a) => new AeropuertoEmb
        {
            aeropuertoId = a._id, codigoIATA = a.codigoIATA, nombre = a.nombre, localidad = a.localidad
        };

        private async Task<string?> ValidarAsync(string origenId, string destinoId, decimal tarifa, string? idActual)
        {
            if (string.IsNullOrEmpty(origenId) || string.IsNullOrEmpty(destinoId)) return "Seleccione origen y destino.";
            if (origenId == destinoId) return "El origen y el destino deben ser distintos.";
            if (tarifa <= 0 || tarifa > 100000) return "La tarifa debe ser mayor que 0 y no superar 100000.";
            var aeropuertos = await _vuelos.AeropuertosAsync();
            if (!aeropuertos.ContainsKey(origenId) || !aeropuertos.ContainsKey(destinoId)) return "El aeropuerto seleccionado no existe.";
            var repetida = await Coleccion.Find(x => x.origen.aeropuertoId == origenId && x.destino.aeropuertoId == destinoId && x._id != idActual).AnyAsync();
            return repetida ? "Ya existe una ruta con ese origen y destino." : null;
        }
    }
}
