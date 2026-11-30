using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "vuelos": lleva EMBEBIDOS la ruta (con origen y destino), la frecuencia y la aeronave.
    // Validaciones y cálculos: Vuelo_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Vuelo
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        // En Mongo se llama "fechaOperacion". Utc: se guarda a las 00:00 UTC
        [BsonElement("fechaOperacion")]
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fecha { get; set; }

        public string estado { get; set; } = default!;

        public VueloRuta ruta { get; set; } = default!;

        public VueloFrecuencia frecuencia { get; set; } = default!;

        // null = vuelo sin aeronave asignada (no se vende)
        public VueloAeronave? aeronave { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class VueloRuta
    {
        [BsonRepresentation(BsonType.ObjectId)]
        public string rutaId { get; set; } = default!;

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal tarifaReferencial { get; set; }

        public AeropuertoEmb origen { get; set; } = default!;

        public AeropuertoEmb destino { get; set; } = default!;
    }

    [BsonIgnoreExtraElements]
    public class VueloFrecuencia
    {
        public int idSql { get; set; }
        public int diaSemana { get; set; }
        public string horaSalida { get; set; } = default!;
        public string horaLlegada { get; set; } = default!;
    }

    [BsonIgnoreExtraElements]
    public class VueloAeronave
    {
        [BsonRepresentation(BsonType.ObjectId)]
        public string aeronaveId { get; set; } = default!;
        public string matricula { get; set; } = default!;
        public string modelo { get; set; } = default!;
        public string fabricante { get; set; } = default!;
        public int capacidadAsientos { get; set; }
    }
}
