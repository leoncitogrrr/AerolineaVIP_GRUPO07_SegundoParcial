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

        // Pantalla 1: inicio (visitante: bienvenida; con sesión: buscador)
        public async Task<IActionResult> Index()
        {
            // El visitante solo ve la bienvenida; el buscador es para usuarios con sesión
            if (User.Identity?.IsAuthenticated != true)
                return View("Bienvenida");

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
        // Con sesión iniciada estas páginas ya no se muestran
        public IActionResult About() =>
            User.Identity?.IsAuthenticated == true ? RedirectToAction(nameof(Index)) : View();

        public IActionResult Contact() =>
            User.Identity?.IsAuthenticated == true ? RedirectToAction(nameof(Index)) : View();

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

        // GET: /Home/Destinos?origen=UIO  -> lista de <option> (HTML parcial) para filtrar el destino con jQuery (sin JSON)
        [Authorize]
        public async Task<IActionResult> Destinos(string origen)
        {
            try
            {
                var lista = await _destinos.DestinosDesdeAsync(origen ?? "");
                return PartialView("_OpcionesDestino", lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los destinos desde {Origen}.", origen);
                return PartialView("_OpcionesDestino", new List<Destino>());
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            ViewBag.RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            return View();
        }
    }
}