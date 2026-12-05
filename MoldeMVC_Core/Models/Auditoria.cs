using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "auditoria" (RF-049): quién, cuándo, qué y con qué resultado. Se crea sola al guardar el primer evento.
    // Validaciones y cálculos: Auditoria_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Auditoria
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fecha { get; set; }

        // Id del usuario de Identity que ejecutó la operación (vacío si fue el sistema)
        public string usuarioId { get; set; } = default!;

        public string operacion { get; set; } = default!;

        // Entidad afectada: tipo (Reserva, Compra, Vuelo...) e identificador
        public string tipoEntidad { get; set; } = default!;

        [BsonIgnoreIfNull]
        public string? entidadId { get; set; }

        // EXITO, RECHAZADO o ERROR
        public string resultado { get; set; } = default!;

        [BsonIgnoreIfNull]
        public string? detalle { get; set; }
    }
}
