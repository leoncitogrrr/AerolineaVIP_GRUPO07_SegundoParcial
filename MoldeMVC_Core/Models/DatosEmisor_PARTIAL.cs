#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de DatosEmisor: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(DatosEmisorMetadata))]
    public partial class DatosEmisor
    {
        [BsonIgnore] public string ContactoTexto => string.Join(" · ", new[] { telefono, correo }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    public class DatosEmisorMetadata
    {
        [Display(Name = "Nombre comercial")]
        public string nombreComercial { get; set; }

        [Display(Name = "Identificación")]
        public string identificacion { get; set; }

        [Display(Name = "Dirección")]
        public string direccion { get; set; }
    }
}
