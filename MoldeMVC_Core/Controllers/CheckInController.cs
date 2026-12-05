using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 15: check-in (abre 7 días antes y cierra 2 horas antes de la salida). La ventana y la autorización están en ServicioReservas.
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class CheckInController : Controller
    {
        private readonly ILogger<CheckInController> _logger;
        private readonly ServicioReservas _reservas;

        public CheckInController(ILogger<CheckInController> logger, ServicioReservas reservas)
        {
            _logger = logger;
            _reservas = reservas;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private bool EsCounter => User.IsInRole(RolesSistema.Counter);

        // GET: /CheckIn?reservaId=...&codigo=RV00000001
        public async Task<IActionResult> Index(string? reservaId, string? codigo)
        {
            try
            {
                var lista = await _reservas.ReservasParaCheckInAsync(reservaId, codigo, UsuarioId, EsCounter);
                ViewData.Cargar(await _reservas.ContextoAsync(lista));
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
                var (asignacion, _) = await _reservas.AsignacionPermitidaAsync(asignacionId, UsuarioId, EsCounter);
                if (asignacion == null)
                {
                    TempData["Error"] = "La asignación no existe o no le pertenece.";   // RF-035: check-in no autorizado
                    return RedirectToAction("Index");
                }

                await _reservas.CheckInAsync(asignacionId, UsuarioId);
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
                var (asignacion, reserva) = await _reservas.AsignacionPermitidaAsync(id, UsuarioId, EsCounter);
                if (asignacion == null || reserva == null)
                {
                    TempData["Error"] = "El pase de abordar no existe.";
                    return RedirectToAction("Index");
                }

                if (!asignacion.TieneCheckIn)
                {
                    TempData["Error"] = "Primero debe completar el check-in.";
                    return RedirectToAction("Index", new { reservaId = reserva._id });
                }

                ViewData.Cargar(await _reservas.ContextoAsync(new[] { reserva }));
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
