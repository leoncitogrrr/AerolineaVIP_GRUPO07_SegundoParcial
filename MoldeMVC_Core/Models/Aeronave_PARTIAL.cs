#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Aeronave: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(AeronaveMetadata))]
    public partial class Aeronave
    {
        [BsonIgnore] public string ModeloTexto => modelo.fabricante + " " + modelo.nombre;
        [BsonIgnore] public int Capacidad => modelo.capacidadAsientos;
    }

    public class AeronaveMetadata
    {
        [Required(ErrorMessage = "La matrícula es obligatoria.")]
        [StringLength(20, ErrorMessage = "Máximo 20 caracteres.")]
        [Display(Name = "Matrícula")]
        public string matricula { get; set; }

        [Required(ErrorMessage = "Seleccione el estado.")]
        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
