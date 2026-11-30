#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Aeropuerto: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(AeropuertoMetadata))]
    public partial class Aeropuerto
    {
        [BsonIgnore] public string EstadoTexto => activo ? "Activo" : "Inactivo";
    }

    public class AeropuertoMetadata
    {
        [Required(ErrorMessage = "El código IATA es obligatorio.")]
        [RegularExpression(@"^[A-Za-z]{3}$", ErrorMessage = "El código IATA debe tener 3 letras.")]
        [Display(Name = "Código IATA")]
        public string codigoIATA { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(120, ErrorMessage = "Máximo 120 caracteres.")]
        [Display(Name = "Nombre")]
        public string nombre { get; set; }

        [Required(ErrorMessage = "La localidad es obligatoria.")]
        [StringLength(80, ErrorMessage = "Máximo 80 caracteres.")]
        [Display(Name = "Localidad")]
        public string localidad { get; set; }

        [Display(Name = "Activo")]
        public bool activo { get; set; }
    }
}
