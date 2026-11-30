#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Reserva: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(ReservaMetadata))]
    public partial class Reserva
    {
        [BsonIgnore] public string CodigoTexto => string.IsNullOrEmpty(codigoReserva) ? "Sin código" : codigoReserva;
        [BsonIgnore] public string FechaTexto => fechaCreacion.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        [BsonIgnore] public string ExpiraTexto => fechaExpiracion == null ? "No expira" : fechaExpiracion.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    public class ReservaMetadata
    {
        [Display(Name = "Código")]
        public string codigoReserva { get; set; }

        [Display(Name = "Creada")]
        public DateTime fechaCreacion { get; set; }

        [Display(Name = "Vence")]
        public DateTime? fechaExpiracion { get; set; }

        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
