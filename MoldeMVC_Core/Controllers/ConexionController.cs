using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Controllers
{
    // "Probar conexión": comprueba SQL Server (Identity) y MongoDB (11 colecciones)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    public class ConexionController : Controller
    {
        private readonly ILogger<ConexionController> _logger;
        private readonly AerolineaMongoContext _mongo;
        private readonly ApplicationDbContext _sql;
        private readonly UserManager<IdentityUser> _userManager;

        public ConexionController(ILogger<ConexionController> logger, AerolineaMongoContext mongo, ApplicationDbContext sql, UserManager<IdentityUser> userManager)
        {
            _logger = logger;
            _mongo = mongo;
            _sql = sql;
            _userManager = userManager;
        }

        // GET: /Conexion
        public async Task<IActionResult> Index()
        {
            ViewBag.SqlOk = false; ViewBag.SqlMensaje = ""; ViewBag.Usuarios = 0;
            ViewBag.MongoOk = false; ViewBag.MongoMensaje = "";
            ViewBag.Colecciones = new List<KeyValuePair<string, long>>();
            ViewBag.BaseSql = ""; ViewBag.BaseMongo = _mongo.Database.DatabaseNamespace.DatabaseName;

            try
            {
                ViewBag.SqlOk = await _sql.Database.CanConnectAsync();
                ViewBag.BaseSql = _sql.Database.GetDbConnection().Database;
                if ((bool)ViewBag.SqlOk) ViewBag.Usuarios = await _userManager.Users.CountAsync();
                else ViewBag.SqlMensaje = "No se pudo abrir la conexión con SQL Server.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al probar SQL Server.");
                ViewBag.SqlMensaje = "Error al conectar con SQL Server: " + ex.Message;
            }

            try
            {
                await _mongo.ProbarConexionAsync();
                ViewBag.MongoOk = true;
                var lista = new List<KeyValuePair<string, long>>();
                var nombres = typeof(AerolineaMongoContext.Colecciones).GetFields().Select(f => (string)f.GetRawConstantValue()!).ToList();
                foreach (var nombre in nombres)
                    lista.Add(new KeyValuePair<string, long>(nombre, await _mongo.Database.GetCollection<BsonDocument>(nombre).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)));
                ViewBag.Colecciones = lista;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al probar MongoDB.");
                ViewBag.MongoMensaje = "Error al conectar con MongoDB: " + ex.Message;
            }
            return View();
        }
    }
}
