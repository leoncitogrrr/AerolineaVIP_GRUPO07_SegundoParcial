using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MoldeMVC_Core.Servicios
{
    // Filtro de permisos por módulo: [AutorizarModulo("Aeropuertos")] en el controlador.
    // Según la acción pedida exige el permiso Ver, Crear, Actualizar o Eliminar del módulo.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class AutorizarModuloAttribute : TypeFilterAttribute
    {
        public AutorizarModuloAttribute(string modulo) : base(typeof(AutorizarModuloFiltro))
        {
            Arguments = new object[] { modulo };
        }
    }

    public class AutorizarModuloFiltro : IAsyncAuthorizationFilter
    {
        private readonly string _modulo;
        private readonly ServicioPermisos _permisos;

        public AutorizarModuloFiltro(string modulo, ServicioPermisos permisos)
        {
            _modulo = modulo;
            _permisos = permisos;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var usuario = context.HttpContext.User;
            if (usuario.Identity?.IsAuthenticated != true)
            {
                context.Result = new ChallengeResult();
                return;
            }
            var accion = AccionPermiso(context.RouteData.Values["action"]?.ToString() ?? "");
            if (!await _permisos.TienePermisoAsync(usuario, _modulo, accion))
                context.Result = new ForbidResult();
        }

        // Nombre de la acción del controlador -> permiso requerido
        private static string AccionPermiso(string accion)
        {
            if (accion.StartsWith("Index") || accion.StartsWith("Details") || accion.StartsWith("Conflictos") || accion.StartsWith("Tramos")) return "Ver";
            if (accion.StartsWith("Create") || accion.StartsWith("Generar") || accion.StartsWith("Agregar")) return "Crear";
            if (accion.StartsWith("Delete") || accion.StartsWith("Quitar")) return "Eliminar";
            return "Actualizar";
        }
    }
}
