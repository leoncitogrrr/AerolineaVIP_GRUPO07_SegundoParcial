namespace MoldeMVC_Core.Models.Configuracion
{
    // Lee la sección "MongoDb" de appsettings.json (cadena de conexión y nombre de la base).
    public class MongoDbSettings
    {
        public string ConnectionString { get; set; } = "mongodb://localhost:27017";
        public string DatabaseName { get; set; } = "AerolineaVIP_MongoBD";
    }
}