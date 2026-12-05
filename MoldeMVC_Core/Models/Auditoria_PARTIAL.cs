#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Auditoria: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(AuditoriaMetadata))]
    public partial class Auditoria
    {
        [BsonIgnore] public string FechaTexto => fecha.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    }

    public class AuditoriaMetadata
    {
        [Display(Name = "Fecha")]
        public DateTime fecha { get; set; }

        [Required(ErrorMessage = "La operación es obligatoria.")]
        [Display(Name = "Operación")]
        public string operacion { get; set; }

        [Required(ErrorMessage = "El tipo de entidad es obligatorio.")]
        [Display(Name = "Entidad")]
        public string tipoEntidad { get; set; }

        [Required(ErrorMessage = "El resultado es obligatorio.")]
        [Display(Name = "Resultado")]
        public string resultado { get; set; }
    }
}
