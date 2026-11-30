using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "pasajeros": solo atributos. Validaciones y cálculos: Pasajero_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Pasajero
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        // En Mongo: { codigo: "CEDULA", descripcion: "Cédula de identidad" } (documento embebido)
        public TipoDocumentoEmb? tipoDocumento { get; set; }

        public string numeroDocumento { get; set; } = default!;

        public string nombres { get; set; } = default!;

        public string apellidos { get; set; } = default!;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime? fechaNacimiento { get; set; }

        public string? correo { get; set; }

        public string? telefono { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaRegistro { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class TipoDocumentoEmb
    {
        public string codigo { get; set; } = default!;
        public string descripcion { get; set; } = default!;
    }
}
