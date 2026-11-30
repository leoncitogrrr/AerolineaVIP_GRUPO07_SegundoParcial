#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Itinerario: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(ItinerarioMetadata))]
    public partial class Itinerario
    {
        [BsonIgnore] public int NumeroTramos => tramos.Count;
    }

    public class ItinerarioMetadata
    {
        [Required(ErrorMessage = "La referencia es obligatoria.")]
        [StringLength(30, ErrorMessage = "Máximo 30 caracteres.")]
        [Display(Name = "Referencia")]
        public string referencia { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(150, ErrorMessage = "Máximo 150 caracteres.")]
        [Display(Name = "Nombre")]
        public string nombre { get; set; }

        [Required(ErrorMessage = "Seleccione el estado.")]
        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
