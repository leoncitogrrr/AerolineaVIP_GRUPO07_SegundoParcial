using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models.Configuracion;
using MoldeMVC_Core.Servicios;

// Cultura invariante: los decimales (tarifas) se envían con punto desde los formularios y no deben depender del idioma del servidor
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// 1) SQL Server: SOLO ASP.NET Core Identity (usuarios, roles, claims, logins externos)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// 2) MongoDB: todas las entidades operacionales (vuelos, reservas, compras...)
builder.Services.Configure<MongoDbSettings>(builder.Configuration.GetSection("MongoDb"));
builder.Services.AddSingleton<IMongoClient>(sp =>
    new MongoClient(sp.GetRequiredService<IOptions<MongoDbSettings>>().Value.ConnectionString));
builder.Services.AddSingleton<AerolineaMongoContext>();
builder.Services.AddScoped<ServicioDestinos>();
builder.Services.AddScoped<ServicioPermisos>();   // permisos por rol (claims)
builder.Services.AddScoped<ServicioVuelos>();
builder.Services.AddSingleton<IReloj, RelojSistema>();   // reloj inyectable (las pruebas lo reemplazan con Moq)
builder.Services.AddScoped<ServicioAuditoria>();         // RF-049
builder.Services.AddScoped<ServicioReservas>();
builder.Services.AddScoped<ServicioSeleccion>();         // pantallas 8 a 10
builder.Services.AddScoped<ServicioPagos>();             // pantalla 11
builder.Services.AddScoped<ServicioProgramacion>();      // vuelos, itinerarios y frecuencias
builder.Services.AddScoped<ServicioValidacionesMaestros>();
builder.Services.AddScoped<ServicioReportes>();
builder.Services.AddHostedService<ExpiradorReservas>();   // libera asientos de reservas vencidas

// 3) Identity con roles (Superusuario, Administrador, Counter, Pasajero)
builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    // Contraseña: mínimo 6 caracteres, sin exigir mayúsculas/símbolos (uso académico)
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;

    options.SignIn.RequireConfirmedAccount = false;   // sin confirmación por correo
    options.User.RequireUniqueEmail = true;           // un correo por usuario
})
.AddRoles<IdentityRole>()                              // habilita RoleManager y [Authorize(Roles = ...)]
.AddEntityFrameworkStores<ApplicationDbContext>();

// MOD-13: inicio de sesión federado con Google (OAuth2/OIDC). Solo se activa si hay credenciales en la configuración:
//   dotnet user-secrets set "Authentication:Google:ClientId" "xxxx.apps.googleusercontent.com"
//   dotnet user-secrets set "Authentication:Google:ClientSecret" "xxxx"
var googleId = builder.Configuration["Authentication:Google:ClientId"];
var googleSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleId) && !string.IsNullOrWhiteSpace(googleSecret))
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleId;
        options.ClientSecret = googleSecret;
    });
}

builder.Services.AddControllersWithViews();

// MOD-13 (guía del inge): login federado con Microsoft (Microsoft Entra ID / Azure).
// Primera entrega: el Id de aplicación cliente y el Valor del secreto van en appsettings.json (sin seguridad adicional).
// Si siguen vacíos, el botón de Microsoft simplemente no aparece.
var microsoftId = builder.Configuration["MicrosoftClientId"];
var microsoftSecret = builder.Configuration["MicrosoftSecretId"];
if (!string.IsNullOrWhiteSpace(microsoftId) && !string.IsNullOrWhiteSpace(microsoftSecret))
{
    // Se agrega Microsoft como proveedor externo de autenticación
    builder.Services.AddAuthentication().AddMicrosoftAccount(opciones =>
    {
        opciones.ClientId = microsoftId;          // "Id. de aplicación cliente" de Azure
        opciones.ClientSecret = microsoftSecret;  // "Valor" del secreto de cliente (no el Id del secreto)
    });
}

// Rutas de la cookie de autenticación de Identity
builder.Services.PostConfigure<CookieAuthenticationOptions>(
    IdentityConstants.ApplicationScheme,
    opciones =>
    {
        opciones.LoginPath = "/Identity/Account/Login";
        opciones.AccessDeniedPath = "/Identity/Account/AccessDenied";
    });

// Sesión: guarda la selección TEMPORAL de asientos hasta confirmar la reserva
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// 4) Arranque: migración de Identity + roles/usuarios iniciales + prueba de Mongo
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();

    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        await context.Database.MigrateAsync();            // crea/actualiza las tablas de Identity
        await IdentidadInicial.SembrarAsync(services);    // roles y usuarios por código (idempotente)
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error al migrar la base de Identity o crear los datos iniciales.");
    }

    try
    {
        await services.GetRequiredService<AerolineaMongoContext>().ProbarConexionAsync();
        logger.LogInformation("Conexión a MongoDB correcta.");
    }
    catch (Exception ex)
    {
        // No se detiene la aplicación: las pantallas de Mongo mostrarán TempData["Error"]
        logger.LogWarning(ex, "No se pudo conectar a MongoDB. Verifique que el servicio esté activo.");
    }
}

// 5) Pipeline HTTP
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();

app.UseAuthentication();   // quién es el usuario (cookie de Identity)
app.UseAuthorization();    // qué puede hacer (roles)

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();