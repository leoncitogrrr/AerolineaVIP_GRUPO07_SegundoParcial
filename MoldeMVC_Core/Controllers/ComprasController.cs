using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Pantallas 11 (pago simulado) y 12 (confirmación). Las validaciones de la tarjeta y el pago viven en ServicioPagos.
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class ComprasController : Controller
    {
        private readonly ILogger<ComprasController> _logger;
        private readonly ServicioReservas _reservas;
        private readonly ServicioPagos _pagos;

        public ComprasController(ILogger<ComprasController> logger, ServicioReservas reservas, ServicioPagos pagos)
        {
            _logger = logger;
            _reservas = reservas;
            _pagos = pagos;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private bool EsCounter => User.IsInRole(RolesSistema.Counter);

        // GET: /Compras/Pagar/{id}  (id = reserva)
        public async Task<IActionResult> Pagar(string id)
        {
            try
            {
                await _reservas.ExpirarVencidasAsync();
                var reserva = await _reservas.ReservaPermitidaAsync(id, UsuarioId, EsCounter);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas", "Reservas");
                }
                if (reserva.estado != "PENDIENTE")
                {
                    TempData["Error"] = reserva.estado == "EXPIRADA"
                        ? "La reserva venció y los asientos fueron liberados."
                        : "Esta reserva no está pendiente de pago.";
                    return RedirectToAction("MisReservas", "Reservas");
                }

                ViewData.Cargar(await _pagos.DatosPagoAsync(reserva));
                return View(reserva);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir el pago de la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cargar la pantalla de pago. Intente nuevamente.";
                return RedirectToAction("MisReservas", "Reservas");
            }
        }

        // POST: el servicio valida la tarjeta y procesa el pago SIMULADO. El número completo y el CVV NO se guardan ni se registran.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pagar(string id, string metodoPago, string marcaTarjeta, string numeroTarjeta,
                                               string nombreTitular, string vencimiento, string cvv)
        {
            try
            {
                var reserva = await _reservas.ReservaPermitidaAsync(id, UsuarioId, EsCounter);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas", "Reservas");
                }

                var resultado = await _pagos.ProcesarPagoAsync(id, metodoPago, marcaTarjeta, numeroTarjeta, nombreTitular, vencimiento, cvv, UsuarioId);

                if (resultado.Aprobado)
                {
                    TempData["Exito"] = resultado.Mensaje;
                    return Redirect("/Compras/Confirmacion/" + id);   // Pantalla 12
                }

                foreach (var e in resultado.Errores) ModelState.AddModelError(e.Campo, e.Mensaje);
                if (resultado.Errores.Count == 0) TempData["Error"] = resultado.Mensaje;

                // Se vuelve a mostrar el formulario (sin el número de tarjeta ni el CVV)
                var actual = await _reservas.ObtenerAsync(id) ?? reserva;
                if (actual.estado != "PENDIENTE") return RedirectToAction("MisReservas", "Reservas");

                ViewData.Cargar(await _pagos.DatosPagoAsync(actual));
                ViewBag.MetodoPago = metodoPago; ViewBag.MarcaTarjeta = marcaTarjeta; ViewBag.NombreTitular = (nombreTitular ?? "").Trim().ToUpper();
                return View(actual);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar el pago de la reserva {ReservaId}.", id);   // sin datos de tarjeta
                TempData["Error"] = "No se pudo procesar el pago. Intente nuevamente.";
                return RedirectToAction("Pagar", new { id });
            }
        }

        // GET: /Compras/Confirmacion/{id}
        public async Task<IActionResult> Confirmacion(string id)
        {
            try
            {
                var reserva = await _reservas.ReservaPermitidaAsync(id, UsuarioId, EsCounter);
                if (reserva == null || reserva.estado != "CONFIRMADA")
                {
                    TempData["Error"] = "La reserva no está confirmada.";
                    return RedirectToAction("MisReservas", "Reservas");
                }

                ViewData.Cargar(await _reservas.DatosConfirmacionAsync(reserva));
                return View(reserva);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la confirmación de la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cargar la confirmación. Revise 'Mis reservas'.";
                return RedirectToAction("MisReservas", "Reservas");
            }
        }
    }
}
