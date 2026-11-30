using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Diagnostics;

namespace MoldeMVC_Core.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioDestinos _destinos;

        public HomeController(ILogger<HomeController> logger, AerolineaMongoContext context, ServicioDestinos destinos)
        {
            _logger = logger;
            _context = context;
            _destinos = destinos;
        }

        // Pantalla 1: página de inicio (pública)
        public async Task<IActionResult> Index()
        {
            // Valores por defecto: si Mongo falla, la página igual se muestra
            ViewBag.Aeropuertos = new List<Aeropuerto>();
            ViewBag.Destinos = new List<Destino>();
            ViewBag.Origen = "UIO";

            try
            {
                ViewBag.Aeropuertos = await _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos)
                    .Find(a => a.activo)
                    .SortBy(a => a.localidad)
                    .ToListAsync();

                ViewBag.Destinos = await _destinos.DestinosDesdeAsync("UIO");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar los datos de la página de inicio.");
                TempData["Error"] = "No se pudieron cargar los destinos. Verifique la conexión con MongoDB.";
            }

            return View();
        }

        // Páginas públicas
        public IActionResult About() => View();

        public IActionResult Contact() => View();

        // GET: /Home/VerRoles  -> roles y permisos del usuario conectado
        [Authorize]
        public async Task<IActionResult> VerRoles([FromServices] RoleManager<IdentityRole> roleManager)
        {
            var roles = User.FindAll(System.Security.Claims.ClaimTypes.Role).Select(c => c.Value).Distinct().OrderBy(r => r).ToList();
            var permisos = new List<string>();
            try
            {
                foreach (var nombre in roles)
                {
                    var rol = await roleManager.FindByNameAsync(nombre);
                    if (rol == null) continue;
                    permisos.AddRange((await roleManager.GetClaimsAsync(rol)).Where(c => c.Type == Permisos.TipoClaim).Select(c => c.Value));
                }
                if (roles.Contains(RolesSistema.Superusuario)) permisos = Permisos.Modulos.SelectMany(m => Permisos.Acciones.Select(a => Permisos.Valor(m, a))).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer los permisos del usuario.");
                TempData["Error"] = "No se pudieron leer los permisos.";
            }
            ViewBag.Roles = roles;
            ViewBag.Permisos = permisos.Distinct().OrderBy(p => p).ToList();
            return View();
        }

        // GET: /Home/Destinos?origen=UIO  -> JSON para filtrar el destino con jQuery
        public async Task<IActionResult> Destinos(string origen)
        {
            try
            {
                var lista = (await _destinos.DestinosDesdeAsync(origen ?? ""))
                    .Select(d => new { codigo = d.Codigo, texto = d.Texto })
                    .ToList();
                return Json(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los destinos desde {Origen}.", origen);
                return Json(new List<object>());
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}