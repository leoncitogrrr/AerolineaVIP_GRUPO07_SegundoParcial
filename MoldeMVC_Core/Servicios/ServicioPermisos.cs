using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Módulos y acciones sobre los que se asignan permisos. Cada permiso es un claim de rol:
    // tipo "Permission" y valor "{Modulo}.{Accion}" (ej. "Aeropuertos.Ver"), guardado en AspNetRoleClaims.
    public static class Permisos
    {
        public const string TipoClaim = "Permission";
        public static readonly string[] Acciones = { "Ver", "Crear", "Actualizar", "Eliminar" };
        public static readonly string[] Modulos = { "Aeropuertos", "Rutas", "Aeronaves", "Vuelos", "Itinerarios", "Pasajeros", "Catalogos" };

        public static string Valor(string modulo, string accion) => modulo + "." + accion;
    }

    public class ServicioPermisos
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<ServicioPermisos> _logger;

        public ServicioPermisos(RoleManager<IdentityRole> roleManager, UserManager<IdentityUser> userManager, ILogger<ServicioPermisos> logger)
        {
            _roleManager = roleManager;
            _userManager = userManager;
            _logger = logger;
        }

        // ¿El usuario tiene el permiso en alguno de sus roles? El Superusuario siempre lo tiene.
        public async Task<bool> TienePermisoAsync(ClaimsPrincipal usuario, string modulo, string accion)
        {
            try
            {
                if (usuario.IsInRole(RolesSistema.Superusuario)) return true;
                var requerido = Permisos.Valor(modulo, accion);
                foreach (var nombre in usuario.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct())
                {
                    var rol = await _roleManager.FindByNameAsync(nombre);
                    if (rol == null) continue;
                    var claims = await _roleManager.GetClaimsAsync(rol);
                    if (claims.Any(c => c.Type == Permisos.TipoClaim && c.Value == requerido)) return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al verificar el permiso {Modulo}.{Accion}.", modulo, accion);
                return false;
            }
        }

        // Permisos (valores "Modulo.Accion") que tiene un rol
        public async Task<HashSet<string>> ObtenerPermisosRolAsync(IdentityRole rol)
        {
            var claims = await _roleManager.GetClaimsAsync(rol);
            return claims.Where(c => c.Type == Permisos.TipoClaim).Select(c => c.Value).ToHashSet();
        }

        // Reemplaza todos los permisos del rol por los indicados
        public async Task GuardarPermisosRolAsync(IdentityRole rol, IEnumerable<string> valores)
        {
            var validos = Permisos.Modulos.SelectMany(m => Permisos.Acciones.Select(a => Permisos.Valor(m, a))).ToHashSet();
            var nuevos = valores.Where(validos.Contains).ToHashSet();
            var actuales = (await _roleManager.GetClaimsAsync(rol)).Where(c => c.Type == Permisos.TipoClaim).ToList();

            foreach (var c in actuales.Where(c => !nuevos.Contains(c.Value)))
                await _roleManager.RemoveClaimAsync(rol, c);
            foreach (var v in nuevos.Where(v => actuales.All(c => c.Value != v)))
                await _roleManager.AddClaimAsync(rol, new Claim(Permisos.TipoClaim, v));
        }

        // Permisos iniciales (idempotente: solo se aplican si el rol aún no tiene ninguno)
        public async Task SembrarPermisosAsync()
        {
            async Task Dar(string nombreRol, IEnumerable<string> modulos, IEnumerable<string> acciones)
            {
                var rol = await _roleManager.FindByNameAsync(nombreRol);
                if (rol == null || (await ObtenerPermisosRolAsync(rol)).Count > 0) return;
                await GuardarPermisosRolAsync(rol, modulos.SelectMany(m => acciones.Select(a => Permisos.Valor(m, a))));
            }
            // Administrador: todo salvo Catálogos (que es del Superusuario); Counter: pasajeros sin eliminar
            await Dar(RolesSistema.Administrador, Permisos.Modulos.Where(m => m != "Catalogos"), Permisos.Acciones);
            await Dar(RolesSistema.Counter, new[] { "Pasajeros" }, new[] { "Ver", "Crear", "Actualizar" });
        }
    }
}
