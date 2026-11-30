using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // Permisos por rol: matriz módulo x acción (Ver/Crear/Actualizar/Eliminar) guardada como claims del rol.
    [Authorize(Roles = RolesSistema.Superusuario)]
    public class PermisosController : Controller
    {
        private readonly ILogger<PermisosController> _logger;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ServicioPermisos _permisos;

        public PermisosController(ILogger<PermisosController> logger, RoleManager<IdentityRole> roleManager, ServicioPermisos permisos)
        {
            _logger = logger;
            _roleManager = roleManager;
            _permisos = permisos;
        }

        // GET: /Permisos?rolId=...
        public async Task<IActionResult> Index(string? rolId)
        {
            try
            {
                // El Superusuario siempre tiene todo: no se edita
                var roles = await _roleManager.Roles.Where(r => r.Name != RolesSistema.Superusuario).OrderBy(r => r.Name).ToListAsync();
                ViewBag.Roles = roles;
                ViewBag.Modulos = Permisos.Modulos;
                ViewBag.Acciones = Permisos.Acciones;

                var rol = roles.FirstOrDefault(r => r.Id == rolId) ?? roles.FirstOrDefault();
                ViewBag.Rol = rol;
                ViewBag.Marcados = rol == null ? new HashSet<string>() : await _permisos.ObtenerPermisosRolAsync(rol);
                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar los permisos.");
                TempData["Error"] = "No se pudieron cargar los permisos.";
                ViewBag.Roles = new List<IdentityRole>(); ViewBag.Modulos = Permisos.Modulos; ViewBag.Acciones = Permisos.Acciones;
                ViewBag.Rol = null; ViewBag.Marcados = new HashSet<string>();
                return View();
            }
        }

        // POST: /Permisos/Guardar  (marcados = valores "Modulo.Accion")
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar(string rolId, List<string>? marcados)
        {
            try
            {
                var rol = await _roleManager.FindByIdAsync(rolId);
                if (rol == null || rol.Name == RolesSistema.Superusuario)
                {
                    TempData["Error"] = "Seleccione un rol válido.";
                    return RedirectToAction(nameof(Index));
                }
                await _permisos.GuardarPermisosRolAsync(rol, marcados ?? new List<string>());
                TempData["Exito"] = "Permisos del rol " + rol.Name + " guardados.";
                return RedirectToAction(nameof(Index), new { rolId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar los permisos del rol {RolId}.", rolId);
                TempData["Error"] = "No se pudieron guardar los permisos. Intente nuevamente.";
                return RedirectToAction(nameof(Index), new { rolId });
            }
        }
    }
}
