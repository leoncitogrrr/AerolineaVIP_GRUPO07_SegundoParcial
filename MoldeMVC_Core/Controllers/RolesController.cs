using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // Gestión de roles (AspNetRoles): crear, renombrar y eliminar. Solo el Superusuario.
    // Los 4 roles del sistema no se pueden renombrar ni eliminar porque el código los usa en [Authorize].
    [Authorize(Roles = RolesSistema.Superusuario)]
    public class RolesController : Controller
    {
        private readonly ILogger<RolesController> _logger;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<IdentityUser> _userManager;

        public RolesController(ILogger<RolesController> logger, RoleManager<IdentityRole> roleManager, UserManager<IdentityUser> userManager)
        {
            _logger = logger;
            _roleManager = roleManager;
            _userManager = userManager;
        }

        // GET: /Roles
        public async Task<IActionResult> Index()
        {
            try
            {
                var roles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
                var conteo = new Dictionary<string, int>();
                foreach (var r in roles) conteo[r.Id] = (await _userManager.GetUsersInRoleAsync(r.Name!)).Count;
                ViewBag.Usuarios = conteo;
                return View(roles);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar los roles.");
                TempData["Error"] = "No se pudo cargar la lista de roles.";
                ViewBag.Usuarios = new Dictionary<string, int>();
                return View(new List<IdentityRole>());
            }
        }

        // GET: /Roles/Create
        public IActionResult Create() => View();

        // POST: /Roles/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string nombre)
        {
            try
            {
                nombre = (nombre ?? "").Trim();
                if (nombre.Length < 3 || nombre.Length > 50) ModelState.AddModelError("nombre", "El nombre debe tener entre 3 y 50 caracteres.");
                else if (await _roleManager.RoleExistsAsync(nombre)) ModelState.AddModelError("nombre", "Ya existe un rol con ese nombre.");
                if (!ModelState.IsValid) return View();

                var r = await _roleManager.CreateAsync(new IdentityRole(nombre));
                if (!r.Succeeded)
                {
                    TempData["Error"] = string.Join(" ", r.Errors.Select(e => e.Description));
                    return View();
                }
                TempData["Exito"] = "Rol creado. Asigne sus permisos.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el rol.");
                TempData["Error"] = "No se pudo crear el rol. Intente nuevamente.";
                return View();
            }
        }

        // POST: /Roles/Delete  (solo roles creados por el usuario y sin usuarios asignados)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                var rol = await _roleManager.FindByIdAsync(id);
                if (rol == null) { TempData["Error"] = "El rol no existe."; return RedirectToAction(nameof(Index)); }
                if (RolesSistema.Todos.Contains(rol.Name!)) { TempData["Error"] = "Los roles del sistema no se pueden eliminar."; return RedirectToAction(nameof(Index)); }
                if ((await _userManager.GetUsersInRoleAsync(rol.Name!)).Count > 0) { TempData["Error"] = "No se puede eliminar: el rol tiene usuarios asignados."; return RedirectToAction(nameof(Index)); }

                var r = await _roleManager.DeleteAsync(rol);
                if (r.Succeeded) TempData["Exito"] = "Rol eliminado.";
                else TempData["Error"] = string.Join(" ", r.Errors.Select(e => e.Description));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el rol {Id}.", id);
                TempData["Error"] = "No se pudo eliminar el rol. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
