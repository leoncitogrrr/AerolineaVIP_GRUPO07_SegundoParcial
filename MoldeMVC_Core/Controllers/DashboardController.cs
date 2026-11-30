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

        public DashboardController(ILogger<DashboardController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas reservas)
        {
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
                await _reservas.ExpirarVencidasAsync();
                var rutas = await _vuelos.RutasAsync();
                var aeropuertos = await _vuelos.AeropuertosAsync();
                var aeronaves = await _vuelos.AeronavesAsync();
                string TextoRuta(string rId) { var r = rutas[rId]; return aeropuertos[r.aeropuertoOrigenId].codigoIATA + " → " + aeropuertos[r.aeropuertoDestinoId].codigoIATA; }

                // Reservas por estado y reservas creadas en los últimos 7 días
                var reservas = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(FilterDefinition<Reserva>.Empty).ToListAsync();
                ViewBag.ReservasPorEstado = reservas.GroupBy(r => r.estado).ToDictionary(g => g.Key, g => (long)g.Count());
                var hoy = DateTime.Today;
                ViewBag.ReservasPorDia = Enumerable.Range(0, 7).Select(i => hoy.AddDays(-6 + i))
                    .Select(dia => new KeyValuePair<string, int>(dia.ToString("dd/MM"), reservas.Count(r => r.fechaCreacion.ToLocalTime().Date == dia))).ToList();

                // Ventas: compras pagadas
                var compras = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras).Find(c => c.estado == "PAGADA").ToListAsync();
                ViewBag.VentasTotal = compras.Sum(c => c.importe);
                ViewBag.Pagadas = compras.Count;

                // Ingresos por ruta (asignaciones confirmadas)
                var asignaciones = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones).Find(a => a.estado == "CONFIRMADA").ToListAsync();
                ViewBag.Pasajeros = (long)asignaciones.Count;
                var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
                var vuelosConf = vueloIds.Count == 0 ? new List<Vuelo>() : await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => vueloIds.Contains(v._id)).ToListAsync();
                var rutaDeVuelo = vuelosConf.ToDictionary(v => v._id, v => v.rutaId);
                ViewBag.IngresosPorRuta = asignaciones.GroupBy(a => TextoRuta(rutaDeVuelo[a.vueloId]))
                    .Select(g => new KeyValuePair<string, decimal>(g.Key, g.Sum(a => a.importeTramo))).OrderByDescending(k => k.Value).ToList();

                // Pagos simulados
                // (los pagos están embebidos en las compras: LINQ sobre el arreglo)
                var estadosPagos = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras).AsQueryable()
                    .SelectMany(c => c.pagos).Select(p => p.estado).ToListAsync();
                ViewBag.PagosAprobados = (long)estadosPagos.Count(e => e == "APROBADO");
                ViewBag.PagosRechazados = (long)estadosPagos.Count(e => e == "RECHAZADO");

                // Ocupación de los próximos vuelos
                var hoyUtc = DateTime.SpecifyKind(hoy, DateTimeKind.Utc);
                var proximos = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos)
                    .Find(v => v.fecha >= hoyUtc && v.aeronave != null && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"))
                    .SortBy(v => v.fecha).Limit(10).ToListAsync();
                ViewBag.VuelosProximos = proximos.Count;
                var ocupados = await _vuelos.OcupadosPorVueloAsync(proximos.Select(v => v._id));
                ViewBag.OcupacionProxima = proximos.Select(v =>
                {
                    int cap = aeronaves[v.aeronaveId!].modelo.capacidadAsientos;
                    int pct = cap == 0 ? 0 : (int)Math.Round(100.0 * ocupados.GetValueOrDefault(v._id) / cap);
                    return new KeyValuePair<string, int>(v.Codigo + " · " + v.fecha.ToString("dd/MM") + " · " + TextoRuta(v.rutaId), pct);
                }).ToList();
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
