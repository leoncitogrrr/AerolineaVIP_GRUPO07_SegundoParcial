using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "itinerarios": los tramos van EMBEBIDOS. Validaciones y cálculos: Itinerario_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Itinerario
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        public string referencia { get; set; } = default!;

        public string nombre { get; set; } = default!;

        public string estado { get; set; } = "ACTIVO";

        // Cada tramo referencia a un vuelo (vueloId)
        public List<TramoItinerario> tramos { get; set; } = new();
    }

    [BsonIgnoreExtraElements]
    public class TramoItinerario
    {
        public int idSql { get; set; }

        public int orden { get; set; }

        [BsonRepresentation(BsonType.ObjectId)]
        public string vueloId { get; set; } = default!;
    }
}
