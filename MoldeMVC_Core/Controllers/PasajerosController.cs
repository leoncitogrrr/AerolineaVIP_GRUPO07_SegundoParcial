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
    // CRUD de pasajeros (estilo scaffolding, todo asíncrono) con el layout compartido
    [Authorize(Roles = RolesSistema.Personal)]
    [AutorizarModulo("Pasajeros")]
    public class PasajerosController : Controller
    {
        private readonly ILogger<PasajerosController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _servicio;

        public PasajerosController(ILogger<PasajerosController> logger, AerolineaMongoContext context, ServicioReservas servicio)
        {
            _logger = logger;
            _context = context;
            _servicio = servicio;
        }

        private IMongoCollection<Pasajero> Coleccion => _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros);

        // GET: /Pasajeros
        public async Task<IActionResult> Index(string? buscar)
        {
            try
            {
                var filtro = Builders<Pasajero>.Filter.Empty;
                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var rx = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                    filtro = Builders<Pasajero>.Filter.Or(Builders<Pasajero>.Filter.Regex(x => x.numeroDocumento, rx), Builders<Pasajero>.Filter.Regex(x => x.nombres, rx), Builders<Pasajero>.Filter.Regex(x => x.apellidos, rx));
                }
                ViewBag.Buscar = buscar ?? "";
                var lista = await Coleccion.Find(filtro).SortBy(x => x.apellidos).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar pasajeros.");
                TempData["Error"] = "No se pudo cargar la lista. Verifique la conexión con MongoDB.";
                ViewBag.Buscar = buscar ?? "";
                return View(new List<Pasajero>());
            }
        }

        // GET: /Pasajeros/Details/{id}
        public async Task<IActionResult> Details(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // GET: /Pasajeros/Create
        public IActionResult Create()
        {
            return View(new Pasajero { tipoDocumentoCodigo = "CEDULA" });
        }

        // POST: /Pasajeros/Create  (las validaciones de datos están en la clase Pasajero_PARTIAL mediante [MetadataType])
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Pasajero modelo)
        {
            try
            {
                ModelState.Remove("_id");      // el identificador lo genera el servidor
                modelo.numeroDocumento = (modelo.numeroDocumento ?? "").Trim().ToUpper();
                modelo.nombres = (modelo.nombres ?? "").Trim();
                modelo.apellidos = (modelo.apellidos ?? "").Trim();
                if (modelo.fechaNacimiento != null) modelo.fechaNacimiento = DateTime.SpecifyKind(modelo.fechaNacimiento.Value.Date, DateTimeKind.Utc);
                if (string.IsNullOrWhiteSpace(modelo.correo)) modelo.correo = null;
                if (string.IsNullOrWhiteSpace(modelo.telefono)) modelo.telefono = null;
                var error = await ValidarNegocioAsync(modelo, null);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid) return View(modelo);

                await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Pasajeros, id =>
                {
                    modelo._id = ObjectId.GenerateNewId().ToString();
                    modelo.idSql = id;
                    modelo.fechaRegistro = DateTime.UtcNow;
                    return modelo;
                });
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear un pasajero.");
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return View(modelo);
            }
        }

        // GET: /Pasajeros/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Pasajeros/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, Pasajero modelo)
        {
            try
            {
                var actual = await BuscarAsync(id);
                if (actual == null) return NoEncontrado();

                modelo.numeroDocumento = (modelo.numeroDocumento ?? "").Trim().ToUpper();
                modelo.nombres = (modelo.nombres ?? "").Trim();
                modelo.apellidos = (modelo.apellidos ?? "").Trim();
                if (modelo.fechaNacimiento != null) modelo.fechaNacimiento = DateTime.SpecifyKind(modelo.fechaNacimiento.Value.Date, DateTimeKind.Utc);
                if (string.IsNullOrWhiteSpace(modelo.correo)) modelo.correo = null;
                if (string.IsNullOrWhiteSpace(modelo.telefono)) modelo.telefono = null;
                var error = await ValidarNegocioAsync(modelo, id);
                if (error != null) ModelState.AddModelError(string.Empty, error);
                if (!ModelState.IsValid)
                {
                    modelo._id = id;
                    return View(modelo);
                }

                // Solo se actualizan los campos editables (no se toca _id ni idSql)
                await Coleccion.UpdateOneAsync(x => x._id == id, Builders<Pasajero>.Update.Set(x => x.tipoDocumento, modelo.tipoDocumento).Set(x => x.numeroDocumento, modelo.numeroDocumento)
                    .Set(x => x.nombres, modelo.nombres).Set(x => x.apellidos, modelo.apellidos).Set(x => x.fechaNacimiento, modelo.fechaNacimiento)
                    .Set(x => x.correo, modelo.correo)
                    .Set(x => x.telefono, modelo.telefono));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar un pasajero {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                modelo._id = id;
                return View(modelo);
            }
        }

        // GET: /Pasajeros/Delete/{id}
        public async Task<IActionResult> Delete(string? id)
        {
            var item = await BuscarAsync(id);
            if (item == null) return NoEncontrado();
            return View(item);
        }

        // POST: /Pasajeros/Delete/{id}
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
                _logger.LogError(ex, "Error al eliminar un pasajero {Id}.", id);
                TempData["Error"] = "No se pudo eliminar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // ---- Apoyo ----

        private async Task<Pasajero?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await Coleccion.Find(x => x._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar un pasajero {Id}.", id);
                return null;
            }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El registro no existe.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> ValidarNegocioAsync(Pasajero m, string? idActual)
        {
            var tipo = m.tipoDocumentoCodigo;
            if (tipo != "CEDULA" && tipo != "PASAPORTE") return "Seleccione Cédula o Pasaporte.";
            if (tipo == "CEDULA" && !System.Text.RegularExpressions.Regex.IsMatch(m.numeroDocumento, @"^\d{10}$")) return "La cédula debe tener 10 dígitos.";
            if (tipo == "PASAPORTE" && !System.Text.RegularExpressions.Regex.IsMatch(m.numeroDocumento, @"^[A-Z0-9]{5,20}$")) return "El pasaporte debe tener de 5 a 20 caracteres alfanuméricos.";
            if (m.fechaNacimiento != null && (m.fechaNacimiento.Value.Date <= new DateTime(1900, 1, 1) || m.fechaNacimiento.Value.Date > DateTime.Today)) return "La fecha de nacimiento debe ser posterior al 01/01/1900 y no futura.";
            var repetido = await Coleccion.Find(x => x.tipoDocumento!.codigo == tipo && x.numeroDocumento == m.numeroDocumento && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un pasajero con ese documento." : null;
        }

        private async Task<string?> DependenciasAsync(Pasajero item)
        {
            // No se elimina un pasajero con asignaciones de asiento
            var usado = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                .Find(a => a.pasajeroId == item._id).AnyAsync();
            return usado ? "No se puede eliminar: el pasajero tiene reservas asociadas." : null;
        }
    }
}
