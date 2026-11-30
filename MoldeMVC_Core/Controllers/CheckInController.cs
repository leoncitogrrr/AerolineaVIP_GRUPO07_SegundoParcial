using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 15: check-in (abre 7 días antes y cierra 2 horas antes de la salida)
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class CheckInController : Controller
    {
        private readonly ILogger<CheckInController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _reservas;

        public CheckInController(ILogger<CheckInController> logger, AerolineaMongoContext context, ServicioReservas reservas)
        {
            _logger = logger;
            _context = context;
            _reservas = reservas;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // GET: /CheckIn?reservaId=...&codigo=RV00000001
        public async Task<IActionResult> Index(string? reservaId, string? codigo)
        {
            try
            {
                var col = _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
                var filtro = Builders<Reserva>.Filter.Eq(r => r.estado, "CONFIRMADA");

                if (User.IsInRole(RolesSistema.Counter))
                {
                    // El counter atiende a cualquier cliente: busca por código de reserva
                    if (!string.IsNullOrWhiteSpace(codigo))
                        filtro &= Builders<Reserva>.Filter.Eq(r => r.codigoReserva, codigo.Trim().ToUpper());
                    else if (!string.IsNullOrEmpty(reservaId))
                        filtro &= Builders<Reserva>.Filter.Eq(r => r._id, reservaId);
                    else
                        filtro &= Builders<Reserva>.Filter.Eq(r => r._id, "000000000000000000000000");   // sin búsqueda no lista nada
                }
                else
                {
                    filtro &= Builders<Reserva>.Filter.Eq(r => r.usuarioId, UsuarioId);
                    if (!string.IsNullOrEmpty(reservaId)) filtro &= Builders<Reserva>.Filter.Eq(r => r._id, reservaId);
                }

                var lista = await col.Find(filtro).SortByDescending(r => r.fechaCreacion).Limit(30).ToListAsync();
                foreach (var kv in await _reservas.ContextoAsync(lista)) ViewData[kv.Key] = kv.Value;
                ViewBag.Codigo = codigo ?? "";
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar el check-in.");
                TempData["Error"] = "No se pudo cargar el check-in. Intente nuevamente.";
                return View(new List<Reserva>());
            }
        }

        // POST: registra el check-in de un pasajero (una asignación)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Realizar(string asignacionId, string reservaId)
        {
            try
            {
                var asignacion = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                    .Find(a => a._id == asignacionId).FirstOrDefaultAsync();
                var reserva = asignacion == null ? null
                    : await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == asignacion.reservaId).FirstOrDefaultAsync();
                if (reserva == null || (reserva.usuarioId != UsuarioId && !User.IsInRole(RolesSistema.Counter)))
                {
                    TempData["Error"] = "La asignación no existe o no le pertenece.";
                    return RedirectToAction("Index");
                }

                await _reservas.CheckInAsync(asignacionId);
                TempData["Exito"] = "Check-in realizado correctamente.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;      // regla de negocio: fuera de ventana, ya hecho, no confirmada...
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar el check-in {AsignacionId}.", asignacionId);
                TempData["Error"] = "No se pudo registrar el check-in. Intente nuevamente.";
            }
            return RedirectToAction("Index", new { reservaId });
        }

        // GET: /CheckIn/Pase/{id}  (pase de abordar imprimible)
        public async Task<IActionResult> Pase(string id)
        {
            try
            {
                var asignacion = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                    .Find(a => a._id == id).FirstOrDefaultAsync();
                var reserva = asignacion == null ? null
                    : await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == asignacion.reservaId).FirstOrDefaultAsync();
                if (asignacion == null || reserva == null || (reserva.usuarioId != UsuarioId && !User.IsInRole(RolesSistema.Counter)))
                {
                    TempData["Error"] = "El pase de abordar no existe.";
                    return RedirectToAction("Index");
                }

                if (!asignacion.TieneCheckIn)
                {
                    TempData["Error"] = "Primero debe completar el check-in.";
                    return RedirectToAction("Index", new { reservaId = reserva._id });
                }

                foreach (var kv in await _reservas.ContextoAsync(new[] { reserva })) ViewData[kv.Key] = kv.Value;
                return View(asignacion);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir el pase de abordar {AsignacionId}.", id);
                TempData["Error"] = "No se pudo cargar el pase de abordar.";
                return RedirectToAction("Index");
            }
        }
    }
}
