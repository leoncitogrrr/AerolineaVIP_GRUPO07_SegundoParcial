using Microsoft.AspNetCore.Identity;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Crea por código los roles y los usuarios iniciales (requisito de la entrega).
    // Es IDEMPOTENTE: se puede ejecutar en cada arranque sin duplicar nada.
    public static class IdentidadInicial
    {
        // Contraseña inicial de TODOS los usuarios de demostración
        private const string ClaveInicial = "Aerolinea2026";

        // (Id fijo, usuario, correo, rol).
        // Los 5 Id "7c1e4a20-000N-..." son los mismos que usa reservas.usuarioId en MongoDB,
        // así "Mis reservas" muestra datos reales de cada pasajero de demostración.
        private static readonly (string Id, string Usuario, string Correo, string Rol)[] Usuarios =
        {
            ("7c1e4a20-0010-4b6e-9a01-000000000010", "superusuario",  "superusuario@aerolineavip.com",  RolesSistema.Superusuario),
            ("7c1e4a20-0011-4b6e-9a01-000000000011", "administrador", "administrador@aerolineavip.com", RolesSistema.Administrador),
            ("7c1e4a20-0012-4b6e-9a01-000000000012", "counter",       "counter@aerolineavip.com",       RolesSistema.Counter),
            ("7c1e4a20-0001-4b6e-9a01-000000000001", "pasajero1",     "pasajero1@aerolineavip.com",     RolesSistema.Pasajero),
            ("7c1e4a20-0002-4b6e-9a01-000000000002", "pasajero2",     "pasajero2@aerolineavip.com",     RolesSistema.Pasajero),
            ("7c1e4a20-0003-4b6e-9a01-000000000003", "pasajero3",     "pasajero3@aerolineavip.com",     RolesSistema.Pasajero),
            ("7c1e4a20-0004-4b6e-9a01-000000000004", "pasajero4",     "pasajero4@aerolineavip.com",     RolesSistema.Pasajero),
            ("7c1e4a20-0005-4b6e-9a01-000000000005", "pasajero5",     "pasajero5@aerolineavip.com",     RolesSistema.Pasajero),
        };

        public static async Task SembrarAsync(IServiceProvider servicios)
        {
            var logger = servicios.GetRequiredService<ILogger<Program>>();
            try
            {
                var roleManager = servicios.GetRequiredService<RoleManager<IdentityRole>>();
                var userManager = servicios.GetRequiredService<UserManager<IdentityUser>>();

                // 1) Roles
                foreach (var rol in RolesSistema.Todos)
                {
                    if (!await roleManager.RoleExistsAsync(rol))
                    {
                        var r = await roleManager.CreateAsync(new IdentityRole(rol));
                        if (!r.Succeeded)
                            logger.LogError("No se pudo crear el rol {Rol}: {Errores}", rol, string.Join("; ", r.Errors.Select(e => e.Description)));
                    }
                }

                // 1b) Permisos iniciales por rol (claims "Permission")
                await servicios.GetRequiredService<ServicioPermisos>().SembrarPermisosAsync();

                // 2) Usuarios y asignación de rol
                foreach (var (id, usuario, correo, rol) in Usuarios)
                {
                    var existente = await userManager.FindByNameAsync(usuario);
                    if (existente == null)
                    {
                        var nuevo = new IdentityUser
                        {
                            Id = id,
                            UserName = usuario,
                            Email = correo,
                            EmailConfirmed = true
                        };
                        var r = await userManager.CreateAsync(nuevo, ClaveInicial);
                        if (!r.Succeeded)
                        {
                            logger.LogError("No se pudo crear el usuario {Usuario}: {Errores}", usuario, string.Join("; ", r.Errors.Select(e => e.Description)));
                            continue;
                        }
                        existente = nuevo;
                    }

                    if (!await userManager.IsInRoleAsync(existente, rol))
                        await userManager.AddToRoleAsync(existente, rol);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error al crear los roles y usuarios iniciales.");
            }
        }
    }
}