#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Asignacion: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(AsignacionMetadata))]
    public partial class Asignacion
    {
        // PENDIENTE (morado) y CONFIRMADA (rojo) ocupan el asiento
        public static readonly string[] EstadosQueOcupan = { "PENDIENTE", "CONFIRMADA" };

        [BsonIgnore] public bool TieneCheckIn => checkIn != null && checkIn.estado == "COMPLETADO";
    }

    public class AsignacionMetadata
    {
        [Display(Name = "Asiento")]
        public int numeroAsiento { get; set; }

        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
