using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // MOD-12: dashboard administrativo con indicadores del negocio (solo Superusuario y Administrador)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    public class DashboardController : Controller
    {
        private readonly ILogger<DashboardController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _reservas;
        private readonly ServicioReportes _reportes;

        public DashboardController(ILogger<DashboardController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas reservas, ServicioReportes reportes)
        {
            _reportes = reportes;
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _reservas = reservas;
        }

        // GET: /Dashboard
        public async Task<IActionResult> Index()
        {
            // Valores por defecto para que la vista nunca falle si Mongo no responde
            ViewBag.ReservasPorEstado = new Dictionary<string, long>();
            ViewBag.VentasTotal = 0m;
            ViewBag.Pagadas = 0;
            ViewBag.PagosAprobados = 0L;
            ViewBag.PagosRechazados = 0L;
            ViewBag.IngresosPorRuta = new List<KeyValuePair<string, decimal>>();
            ViewBag.OcupacionProxima = new List<KeyValuePair<string, int>>();
            ViewBag.VuelosProximos = 0;
            ViewBag.Pasajeros = 0L;
            ViewBag.ReservasPorDia = new List<KeyValuePair<string, int>>();

            try
            {
                ViewData.Cargar(await _reportes.DashboardAsync());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al calcular el dashboard.");
                TempData["Error"] = "No se pudieron calcular los indicadores. Verifique la conexión con MongoDB.";
            }
            return View();
        }
    }
}
