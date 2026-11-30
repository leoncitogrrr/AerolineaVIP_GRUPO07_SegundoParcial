using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "datosEmisor": un solo documento con los datos del comprobante académico.
    // Validaciones y cálculos: DatosEmisor_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class DatosEmisor
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        public string nombreComercial { get; set; } = default!;

        public string identificacion { get; set; } = default!;

        public string direccion { get; set; } = default!;

        public string? telefono { get; set; }

        public string? correo { get; set; }

        public string leyendaComprobante { get; set; } = default!;
    }
}
