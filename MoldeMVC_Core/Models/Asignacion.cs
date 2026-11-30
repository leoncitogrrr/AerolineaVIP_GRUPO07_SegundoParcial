using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "asignaciones": el asiento de un pasajero en un vuelo de una reserva. El check-in va EMBEBIDO (1:1).
    // Validaciones y cálculos: Asignacion_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Asignacion
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        [BsonRepresentation(BsonType.ObjectId)]
        public string reservaId { get; set; } = default!;

        [BsonRepresentation(BsonType.ObjectId)]
        public string pasajeroId { get; set; } = default!;

        [BsonRepresentation(BsonType.ObjectId)]
        public string vueloId { get; set; } = default!;

        public int numeroAsiento { get; set; }

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal importeTramo { get; set; }

        public string estado { get; set; } = default!;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaAsignacion { get; set; }

        // null = aún sin check-in
        public CheckInEmb? checkIn { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class CheckInEmb
    {
        public int idSql { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaRegistro { get; set; }

        public string estado { get; set; } = default!;
    }
}
