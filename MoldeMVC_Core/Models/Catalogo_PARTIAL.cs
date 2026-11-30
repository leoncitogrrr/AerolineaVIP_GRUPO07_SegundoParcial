#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Catalogo: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(CatalogoMetadata))]
    public partial class Catalogo
    {
        [BsonIgnore] public bool Vigente => activo && (activa ?? true);
    }

    public class CatalogoMetadata
    {
        [Required(ErrorMessage = "El tipo es obligatorio.")]
        [StringLength(40, ErrorMessage = "Máximo 40 caracteres.")]
        [Display(Name = "Tipo")]
        public string tipo { get; set; }

        [Required(ErrorMessage = "El código es obligatorio.")]
        [StringLength(40, ErrorMessage = "Máximo 40 caracteres.")]
        [Display(Name = "Código")]
        public string codigo { get; set; }

        [Required(ErrorMessage = "La descripción es obligatoria.")]
        [StringLength(200, ErrorMessage = "Máximo 200 caracteres.")]
        [Display(Name = "Descripción")]
        public string descripcion { get; set; }

        [Display(Name = "Activo")]
        public bool activo { get; set; }
    }
}
