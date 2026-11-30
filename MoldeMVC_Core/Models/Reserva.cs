using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "reservas": usuarioId es el Id de AspNetUsers (SQL Server); no hay llave foránea física entre motores.
    // Validaciones y cálculos: Reserva_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Reserva
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        public string codigoReserva { get; set; } = default!;

        public string usuarioId { get; set; } = default!;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaCreacion { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime? fechaExpiracion { get; set; }

        public string estado { get; set; } = default!;
    }
}
