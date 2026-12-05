using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Models.Configuracion;

namespace MoldeMVC_Core.Data
{
    // Punto único de acceso a MongoDB (AerolineaVIP_MongoBD). Se registra como Singleton:
    // MongoClient es seguro entre hilos y mantiene su propio pool de conexiones.
    public class AerolineaMongoContext
    {
        public IMongoDatabase Database { get; }

        public AerolineaMongoContext(IMongoClient cliente, IOptions<MongoDbSettings> opciones)
        {
            Database = cliente.GetDatabase(opciones.Value.DatabaseName);
        }

        // Nombres de las colecciones de AerolineaVIP_MongoBD (evita escribir textos sueltos en los controladores)
        public static class Colecciones
        {
            public const string Catalogos = "catalogos";
            public const string Aeropuertos = "aeropuertos";
            public const string Rutas = "rutas";
            public const string Aeronaves = "aeronaves";
            public const string Vuelos = "vuelos";
            public const string Pasajeros = "pasajeros";
            public const string Itinerarios = "itinerarios";
            public const string Reservas = "reservas";
            public const string Asignaciones = "asignaciones";
            public const string Compras = "compras";
            public const string DatosEmisor = "datosEmisor";
            public const string Auditoria = "auditoria";     // RF-049 (se crea sola al registrar el primer evento)
        }

        // Devuelve una colección tipada: Contexto.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos)
        public IMongoCollection<T> Coleccion<T>(string nombre) => Database.GetCollection<T>(nombre);

        // Comprueba que Mongo responde (se usa en el arranque y en la página "Probar conexión")
        public async Task<bool> ProbarConexionAsync(CancellationToken ct = default)
        {
            await Database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: ct);
            return true;
        }
    }
}