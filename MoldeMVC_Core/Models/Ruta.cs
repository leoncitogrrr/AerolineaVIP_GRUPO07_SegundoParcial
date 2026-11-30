using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "rutas": origen y destino van EMBEBIDOS (copia resumida del aeropuerto) y las frecuencias también.
    // Validaciones y cálculos: Ruta_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Ruta
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        public AeropuertoEmb origen { get; set; } = default!;

        public AeropuertoEmb destino { get; set; } = default!;

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal tarifaReferencial { get; set; }

        public bool activa { get; set; }

        public List<FrecuenciaRuta> frecuencias { get; set; } = new();
    }

    // Aeropuerto resumido que se embebe en rutas y vuelos
    [BsonIgnoreExtraElements]
    public class AeropuertoEmb
    {
        [BsonRepresentation(BsonType.ObjectId)]
        public string aeropuertoId { get; set; } = default!;
        public string codigoIATA { get; set; } = default!;
        public string nombre { get; set; } = default!;
        public string localidad { get; set; } = default!;
    }

    [BsonIgnoreExtraElements]
    public class FrecuenciaRuta
    {
        public int idSql { get; set; }
        public int diaSemana { get; set; }      // 1 = lunes ... 7 = domingo
        public string horaSalida { get; set; } = default!;
        public string horaLlegada { get; set; } = default!;
        public bool activa { get; set; }
    }
}
