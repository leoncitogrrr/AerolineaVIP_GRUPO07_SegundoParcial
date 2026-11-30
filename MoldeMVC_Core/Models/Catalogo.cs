using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "catalogos": solo atributos. Validaciones y cálculos: Catalogo_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Catalogo
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public string tipo { get; set; } = default!;

        public string codigo { get; set; } = default!;

        public string descripcion { get; set; } = default!;

        public bool activo { get; set; } = true;

        // En la base de Jeremy las marcas de tarjeta usan "activa" en lugar de "activo"
        [BsonIgnoreIfNull]
        public bool? activa { get; set; }
    }
}
