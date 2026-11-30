using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace MoldeMVC_Core.Controllers
{
    // Pantallas 11 (pago simulado) y 12 (confirmación)
    [Authorize(Roles = RolesSistema.CompraPasajes)]
    public class ComprasController : Controller
    {
        private readonly ILogger<ComprasController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _reservas;

        public ComprasController(ILogger<ComprasController> logger, AerolineaMongoContext context, ServicioReservas reservas)
        {
            _logger = logger;
            _context = context;
            _reservas = reservas;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // GET: /Compras/Pagar/{id}  (id = reserva)
        public async Task<IActionResult> Pagar(string id)
        {
            try
            {
                await _reservas.ExpirarVencidasAsync();
                var reserva = await ReservaPermitidaAsync(id);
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

                await CargarPagoAsync(reserva);
                return View(reserva);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir el pago de la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cargar la pantalla de pago. Intente nuevamente.";
                return RedirectToAction("MisReservas", "Reservas");
            }
        }

        // POST: valida la tarjeta en el servidor y procesa el pago SIMULADO. El número completo y el CVV NO se guardan ni se registran.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pagar(string id, string metodoPago, string marcaTarjeta, string numeroTarjeta,
                                               string nombreTitular, string vencimiento, string cvv)
        {
            try
            {
                var reserva = await ReservaPermitidaAsync(id);
                if (reserva == null)
                {
                    TempData["Error"] = "La reserva no existe o no le pertenece.";
                    return RedirectToAction("MisReservas", "Reservas");
                }

                numeroTarjeta = Regex.Replace(numeroTarjeta ?? "", @"[\s-]", "");
                nombreTitular = (nombreTitular ?? "").Trim().ToUpper();
                cvv = (cvv ?? "").Trim();
                vencimiento = (vencimiento ?? "").Trim();

                var metodos = await CodigosCatalogoAsync("MetodoPago");
                var marcas = await CodigosCatalogoAsync("MarcaTarjeta");

                if (!metodos.Contains(metodoPago ?? ""))
                    ModelState.AddModelError("metodoPago", "Seleccione un método de pago.");
                if (!marcas.Contains(marcaTarjeta ?? ""))
                    ModelState.AddModelError("marcaTarjeta", "Seleccione la marca de la tarjeta.");
                if (!Regex.IsMatch(numeroTarjeta, @"^\d{13,19}$"))
                    ModelState.AddModelError("numeroTarjeta", "El número de tarjeta debe tener entre 13 y 19 dígitos.");
                if (!Regex.IsMatch(nombreTitular, @"^[A-ZÁÉÍÓÚÜÑ ]{3,60}$"))
                    ModelState.AddModelError("nombreTitular", "Ingrese el nombre del titular (solo letras).");
                if (!Regex.IsMatch(cvv, @"^\d{3,4}$"))
                    ModelState.AddModelError("cvv", "El código de seguridad debe tener 3 o 4 dígitos.");

                var m = Regex.Match(vencimiento, @"^(0[1-9]|1[0-2])/(\d{2})$");
                if (!m.Success)
                {
                    ModelState.AddModelError("vencimiento", "Use el formato MM/AA.");
                }
                else
                {
                    var ultimoDia = new DateTime(2000 + int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value), 1).AddMonths(1).AddDays(-1);
                    if (ultimoDia < DateTime.Today)
                        ModelState.AddModelError("vencimiento", "La tarjeta está vencida.");
                }

                if (!ModelState.IsValid)
                {
                    await CargarPagoAsync(reserva);
                    ViewBag.MetodoPago = metodoPago; ViewBag.MarcaTarjeta = marcaTarjeta; ViewBag.NombreTitular = nombreTitular;
                    return View(reserva);
                }

                var resultado = await _reservas.PagarAsync(id, metodoPago!, marcaTarjeta!, numeroTarjeta, nombreTitular);
                if (resultado.Aprobado)
                {
                    TempData["Exito"] = resultado.Mensaje;
                    return Redirect("/Compras/Confirmacion/" + id);   // Pantalla 12
                }

                TempData["Error"] = resultado.Mensaje;
                await CargarPagoAsync(reserva);
                ViewBag.MetodoPago = metodoPago; ViewBag.MarcaTarjeta = marcaTarjeta; ViewBag.NombreTitular = nombreTitular;
                var actual = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == id).FirstAsync();
                if (actual.estado != "PENDIENTE") return RedirectToAction("MisReservas", "Reservas");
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
                var reserva = await ReservaPermitidaAsync(id);
                if (reserva == null || reserva.estado != "CONFIRMADA")
                {
                    TempData["Error"] = "La reserva no está confirmada.";
                    return RedirectToAction("MisReservas", "Reservas");
                }

                foreach (var kv in await _reservas.ContextoAsync(new[] { reserva })) ViewData[kv.Key] = kv.Value;
                var compra = ((Dictionary<string, Compra>)ViewBag.Compras)[reserva._id];
                ViewBag.Pago = compra.pagos.FirstOrDefault(p => p.estado == "APROBADO");
                ViewBag.Comprobantes = compra.comprobantes.Where(c => c.tipo != "NOTA_CREDITO").ToList();
                return View(reserva);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al abrir la confirmación de la reserva {ReservaId}.", id);
                TempData["Error"] = "No se pudo cargar la confirmación. Revise 'Mis reservas'.";
                return RedirectToAction("MisReservas", "Reservas");
            }
        }

        // ---- Apoyo ----

        private async Task<Reserva?> ReservaPermitidaAsync(string id)
        {
            if (string.IsNullOrEmpty(id) || !MongoDB.Bson.ObjectId.TryParse(id, out _)) return null;
            var reserva = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null) return null;
            if (reserva.usuarioId != UsuarioId && !User.IsInRole(RolesSistema.Counter)) return null;
            return reserva;
        }

        private async Task<List<string>> CodigosCatalogoAsync(string tipo)
        {
            var lista = await _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos)
                .Find(c => c.tipo == tipo).ToListAsync();
            return lista.Where(c => c.Vigente).Select(c => c.codigo).ToList();
        }

        private async Task CargarPagoAsync(Reserva reserva)
        {
            foreach (var kv in await _reservas.ContextoAsync(new[] { reserva })) ViewData[kv.Key] = kv.Value;
            var metodos = await _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos).Find(c => c.tipo == "MetodoPago").ToListAsync();
            var marcas = await _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos).Find(c => c.tipo == "MarcaTarjeta").ToListAsync();
            ViewBag.Metodos = metodos.Where(c => c.Vigente).ToList();
            ViewBag.Marcas = marcas.Where(c => c.Vigente).ToList();
        }
    }
}
