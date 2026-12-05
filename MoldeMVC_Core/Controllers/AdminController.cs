using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 17 (panel de accesos), 20 (gestión de usuarios, pasajeros y reservas) y 21 (reportes)
    [Authorize(Roles = RolesSistema.Personal)]
    public class AdminController : Controller
    {
        private readonly ILogger<AdminController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _reservas;
        private readonly ServicioReportes _reportes;
        private readonly UserManager<IdentityUser> _userManager;

        public AdminController(ILogger<AdminController> logger, AerolineaMongoContext context, ServicioVuelos vuelos,
                               ServicioReservas reservas, ServicioReportes reportes, UserManager<IdentityUser> userManager)
        {
            _reportes = reportes;
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _reservas = reservas;
            _userManager = userManager;
        }

        // ================= PANTALLA 17: PANEL DE ACCESOS =================
        [Authorize(Roles = RolesSistema.SoloGestion)]
        public async Task<IActionResult> Index()
        {
            try
            {
                var (vuelosHoy, pendientes, sinAeronave) = await _reportes.IndicadoresAsync();
                ViewBag.VuelosHoy = vuelosHoy; ViewBag.ReservasPendientes = pendientes; ViewBag.SinAeronave = sinAeronave;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar el panel de accesos.");
                TempData["Error"] = "No se pudieron cargar los indicadores. Verifique la conexión con MongoDB.";
                ViewBag.VuelosHoy = 0L; ViewBag.ReservasPendientes = 0L; ViewBag.SinAeronave = 0L;
            }
            return View();
        }

        // ================= PANTALLA 20: GESTIÓN =================
        // GET: /Admin/Gestion?tab=usuarios|pasajeros|reservas&buscar=&estado=
        public async Task<IActionResult> Gestion(string? tab, string? buscar, string? estado)
        {
            bool gestor = User.IsInRole(RolesSistema.Superusuario) || User.IsInRole(RolesSistema.Administrador);
            // El counter solo trabaja con reservas de clientes
            tab = !gestor ? "reservas" : (tab == "usuarios" || tab == "pasajeros" ? tab : "reservas");
            ViewBag.Tab = tab; ViewBag.Buscar = buscar ?? ""; ViewBag.Estado = estado ?? ""; ViewBag.Gestor = gestor;
            ViewBag.Usuarios = new List<IdentityUser>();
            ViewBag.RolesUsuario = new Dictionary<string, IList<string>>();
            ViewBag.Pasajeros = new List<Pasajero>();
            ViewBag.NombresUsuario = new Dictionary<string, string>();
            ViewBag.Compras = new Dictionary<string, Compra>();
            ViewBag.Asignaciones = new Dictionary<string, List<Asignacion>>();
            var reservasVacio = new List<Reserva>();

            try
            {
                if (tab == "usuarios")
                {
                    var consulta = _userManager.Users.AsQueryable();
                    if (!string.IsNullOrWhiteSpace(buscar))
                    {
                        var b = buscar.Trim().ToUpper();
                        consulta = consulta.Where(u => u.NormalizedUserName!.Contains(b) || u.NormalizedEmail!.Contains(b));
                    }
                    var usuarios = await consulta.OrderBy(u => u.UserName).Take(100).ToListAsync();
                    var roles = new Dictionary<string, IList<string>>();
                    foreach (var u in usuarios) roles[u.Id] = await _userManager.GetRolesAsync(u);
                    if (!string.IsNullOrEmpty(estado)) usuarios = usuarios.Where(u => roles[u.Id].Contains(estado)).ToList();
                    ViewBag.Usuarios = usuarios; ViewBag.RolesUsuario = roles;
                }
                else if (tab == "pasajeros")
                {
                    var filtro = Builders<Pasajero>.Filter.Empty;
                    if (!string.IsNullOrWhiteSpace(buscar))
                    {
                        var rx = new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i");
                        filtro = Builders<Pasajero>.Filter.Or(Builders<Pasajero>.Filter.Regex(p => p.numeroDocumento, rx),
                            Builders<Pasajero>.Filter.Regex(p => p.nombres, rx), Builders<Pasajero>.Filter.Regex(p => p.apellidos, rx));
                    }
                    ViewBag.Pasajeros = await _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros).Find(filtro).SortBy(p => p.apellidos).Limit(100).ToListAsync();
                }
                else
                {
                    await _reservas.ExpirarVencidasAsync();
                    var filtro = Builders<Reserva>.Filter.Empty;
                    if (!string.IsNullOrWhiteSpace(buscar))
                        filtro &= Builders<Reserva>.Filter.Regex(r => r.codigoReserva, new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(buscar.Trim()), "i"));
                    if (!string.IsNullOrEmpty(estado)) filtro &= Builders<Reserva>.Filter.Eq(r => r.estado, estado);

                    var lista = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(filtro).SortByDescending(r => r.fechaCreacion).Limit(100).ToListAsync();
                    foreach (var kv in await _reservas.ContextoAsync(lista)) ViewData[kv.Key] = kv.Value;

                    // Nombres de usuario (Identity) para mostrar quién reservó
                    var nombres = new Dictionary<string, string>();
                    foreach (var id in lista.Select(r => r.usuarioId).Distinct())
                    {
                        var u = await _userManager.FindByIdAsync(id);
                        nombres[id] = u?.UserName ?? "(usuario eliminado)";
                    }
                    ViewBag.NombresUsuario = nombres;
                    return View(lista);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en la gestión de {Tab}.", tab);
                TempData["Error"] = "No se pudieron cargar los datos. Intente nuevamente.";
            }
            return View(reservasVacio);
        }

        // GET: /Admin/Historial?usuarioId=...  |  ?reservaId=...  → reservas, compras y pagos relacionados (solo lectura)
        public async Task<IActionResult> Historial(string? usuarioId, string? reservaId)
        {
            try
            {
                var colRes = _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
                List<Reserva> lista;
                if (!string.IsNullOrEmpty(reservaId) && ObjectId.TryParse(reservaId, out _))
                    lista = await colRes.Find(r => r._id == reservaId).ToListAsync();
                else if (!string.IsNullOrEmpty(usuarioId))
                    lista = await colRes.Find(r => r.usuarioId == usuarioId).SortByDescending(r => r.fechaCreacion).ToListAsync();
                else
                    lista = new List<Reserva>();

                foreach (var kv in await _reservas.ContextoAsync(lista)) ViewData[kv.Key] = kv.Value;
                // Los pagos están embebidos en cada compra
                ViewBag.PagosPorCompra = ((Dictionary<string, Compra>)ViewBag.Compras).Values.ToDictionary(c => c._id, c => c.pagos.OrderBy(p => p.idSql).ToList());
                var u = string.IsNullOrEmpty(usuarioId) ? null : await _userManager.FindByIdAsync(usuarioId);
                ViewBag.Usuario = u?.UserName ?? "";
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar el historial.");
                TempData["Error"] = "No se pudo cargar el historial. Intente nuevamente.";
                return RedirectToAction(nameof(Gestion));
            }
        }

        // ================= PANTALLA 21: CONSULTAS Y REPORTES =================
        // GET: /Admin/Reportes?consulta=ocupacion&desde=&hasta=&rutaId=&aeronaveId=&estado=
        [Authorize(Roles = RolesSistema.SoloGestion)]
        public async Task<IActionResult> Reportes(string? consulta, DateTime? desde, DateTime? hasta, string? rutaId, string? aeronaveId, string? estado)
        {
            consulta = consulta == "reservas" || consulta == "pagos" ? consulta : "ocupacion";
            var d = (desde ?? DateTime.Today.AddDays(-30)).Date;
            var h = (hasta ?? DateTime.Today.AddDays(30)).Date;
            ViewBag.Consulta = consulta; ViewBag.Desde = d; ViewBag.Hasta = h;
            ViewBag.RutaId = rutaId ?? ""; ViewBag.AeronaveId = aeronaveId ?? ""; ViewBag.Estado = estado ?? "";
            ViewBag.Columnas = new string[0];
            ViewBag.Filas = new List<string[]>();
            ViewBag.Corte = DateTime.Now;
            ViewBag.Ejecutada = Request.Query.ContainsKey("consulta");
            ViewBag.Rutas = new Dictionary<string, Ruta>();
            ViewBag.AeropuertosDic = new Dictionary<string, Aeropuerto>();
            ViewBag.Aeronaves = new Dictionary<string, Aeronave>();

            try
            {
                ViewBag.Rutas = await _vuelos.RutasAsync();
                ViewBag.AeropuertosDic = await _vuelos.AeropuertosAsync();
                ViewBag.Aeronaves = await _vuelos.AeronavesAsync();

                if (!(bool)ViewBag.Ejecutada) return View();
                if (!ServicioReportes.RangoValido(d, h))
                {
                    ModelState.AddModelError(string.Empty, "El rango no es válido: 'hasta' no puede ser anterior a 'desde' y el máximo es de 366 días.");
                    return View();
                }

                var (columnas, filas) = await _reportes.EjecutarAsync(consulta, d, h, rutaId, aeronaveId, estado);
                ViewBag.Columnas = columnas;
                ViewBag.Filas = filas;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al ejecutar la consulta {Consulta}.", consulta);
                TempData["Error"] = "No se pudo ejecutar la consulta. Intente nuevamente.";
            }
            return View();
        }
    }
}
