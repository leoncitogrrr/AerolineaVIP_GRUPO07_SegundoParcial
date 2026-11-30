using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // MOD-11: gestión de usuarios y asignación de roles. Solo Superusuario y Administrador.
    // Reglas: el Superusuario gestiona todo; el Administrador solo Counter y Pasajero de OTRAS personas;
    // nadie cambia sus propios roles y siempre debe quedar al menos un Superusuario.
    [Authorize(Roles = RolesSistema.SoloGestion)]
    public class UsuariosController : Controller
    {
        private readonly ILogger<UsuariosController> _logger;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public UsuariosController(ILogger<UsuariosController> logger, UserManager<IdentityUser> userManager, RoleManager<IdentityRole> roleManager)
        {
            _logger = logger;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        private bool EsSuper => User.IsInRole(RolesSistema.Superusuario);
        private string YoId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Roles que quien está conectado puede asignar o quitar
        private string[] RolesGestionables => EsSuper ? RolesSistema.Todos : new[] { RolesSistema.Counter, RolesSistema.Pasajero };

        // GET: /Usuarios?buscar=&rol=
        public async Task<IActionResult> Index(string? buscar, string? rol)
        {
            try
            {
                var consulta = _userManager.Users.AsQueryable();
                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var b = buscar.Trim().ToUpper();
                    consulta = consulta.Where(u => u.NormalizedUserName!.Contains(b) || u.NormalizedEmail!.Contains(b));
                }
                var usuarios = await consulta.OrderBy(u => u.UserName).Take(200).ToListAsync();

                var roles = new Dictionary<string, IList<string>>();
                foreach (var u in usuarios) roles[u.Id] = await _userManager.GetRolesAsync(u);
                if (!string.IsNullOrEmpty(rol)) usuarios = usuarios.Where(u => roles[u.Id].Contains(rol)).ToList();

                ViewBag.RolesUsuario = roles;
                ViewBag.Gestionables = RolesGestionables;
                ViewBag.Buscar = buscar ?? "";
                ViewBag.Rol = rol ?? "";
                ViewBag.YoId = YoId;
                return View(usuarios);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar usuarios y roles.");
                TempData["Error"] = "No se pudo cargar la lista de usuarios. Verifique la conexión con SQL Server.";
                ViewBag.RolesUsuario = new Dictionary<string, IList<string>>();
                ViewBag.Gestionables = RolesGestionables; ViewBag.Buscar = ""; ViewBag.Rol = ""; ViewBag.YoId = YoId;
                return View(new List<IdentityUser>());
            }
        }

        // POST: agrega o quita un rol (AddToRole / RemoveFromRole)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Asignar(string userId, string rol, string accion)
        {
            try
            {
                var usuario = await _userManager.FindByIdAsync(userId);
                if (usuario == null) { TempData["Error"] = "El usuario no existe."; return RedirectToAction(nameof(Index)); }

                if (!RolesSistema.Todos.Contains(rol)) { TempData["Error"] = "Seleccione un rol válido."; return RedirectToAction(nameof(Index)); }
                if (!RolesGestionables.Contains(rol)) { TempData["Error"] = "Solo el SuperUsuario puede asignar roles."; return RedirectToAction(nameof(Index)); }
                if (usuario.Id == YoId) { TempData["Error"] = "No puede modificar sus propios roles."; return RedirectToAction(nameof(Index)); }

                var actuales = await _userManager.GetRolesAsync(usuario);
                // El Administrador tampoco toca a quienes ya tienen un rol elevado
                if (!EsSuper && (actuales.Contains(RolesSistema.Superusuario) || actuales.Contains(RolesSistema.Administrador)))
                {
                    TempData["Error"] = "Solo el SuperUsuario puede asignar roles.";
                    return RedirectToAction(nameof(Index));
                }

                IdentityResult resultado;
                if (accion == "quitar")
                {
                    if (rol == RolesSistema.Superusuario && (await _userManager.GetUsersInRoleAsync(RolesSistema.Superusuario)).Count <= 1)
                    {
                        TempData["Error"] = "Debe existir al menos un Superusuario.";
                        return RedirectToAction(nameof(Index));
                    }
                    resultado = await _userManager.RemoveFromRoleAsync(usuario, rol);
                }
                else
                {
                    if (actuales.Contains(rol)) { TempData["Error"] = "El usuario ya tiene ese rol."; return RedirectToAction(nameof(Index)); }
                    resultado = await _userManager.AddToRoleAsync(usuario, rol);
                }

                if (resultado.Succeeded) TempData["Exito"] = "Cambios guardados.";
                else TempData["Error"] = string.Join(" ", resultado.Errors.Select(e => e.Description));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al asignar el rol {Rol} al usuario {UserId}.", rol, userId);
                TempData["Error"] = "No se pudo cambiar el rol. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Index));
        }

        // GET: /Roles/Create  (usuario interno)
        public IActionResult Create()
        {
            ViewBag.Gestionables = RolesGestionables;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string userName, string email, string password, string rol)
        {
            ViewBag.Gestionables = RolesGestionables;
            try
            {
                userName = (userName ?? "").Trim();
                email = (email ?? "").Trim();

                if (userName.Length < 3 || userName.Length > 50) ModelState.AddModelError("userName", "El usuario debe tener entre 3 y 50 caracteres.");
                if (!System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) ModelState.AddModelError("email", "Ingrese un correo válido.");
                if ((password ?? "").Length < 6) ModelState.AddModelError("password", "La contraseña debe tener al menos 6 caracteres.");
                if (!RolesGestionables.Contains(rol)) ModelState.AddModelError("rol", EsSuper ? "Seleccione un rol válido." : "Solo el SuperUsuario puede asignar roles elevados.");
                if (!ModelState.IsValid) return View();

                var usuario = new IdentityUser { UserName = userName, Email = email, EmailConfirmed = true };
                var resultado = await _userManager.CreateAsync(usuario, password!);
                if (!resultado.Succeeded)
                {
                    foreach (var e in resultado.Errors) ModelState.AddModelError(string.Empty, e.Description);
                    return View();
                }
                await _userManager.AddToRoleAsync(usuario, rol);
                TempData["Exito"] = "Usuario creado.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el usuario.");
                TempData["Error"] = "No se pudo crear el usuario. Intente nuevamente.";
                return View();
            }
        }
    }
}
