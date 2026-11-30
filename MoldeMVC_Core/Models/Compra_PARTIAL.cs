#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Compra: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(CompraMetadata))]
    public partial class Compra
    {
        [BsonIgnore] public string FechaTexto => fechaCompra.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        [BsonIgnore] public string ImporteTexto => "$ " + importe.ToString("N2", CultureInfo.InvariantCulture) + " " + moneda;
    }

    public class CompraMetadata
    {
        [Display(Name = "Importe")]
        public decimal importe { get; set; }

        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
