#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Ruta: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(RutaMetadata))]
    public partial class Ruta
    {
        [BsonIgnore] public string aeropuertoOrigenId => origen?.aeropuertoId ?? "";
        [BsonIgnore] public string aeropuertoDestinoId => destino?.aeropuertoId ?? "";
        [BsonIgnore] public string RutaTexto => origen.codigoIATA + " → " + destino.codigoIATA;
        [BsonIgnore] public string PrecioTexto => "$ " + tarifaReferencial.ToString("N2", CultureInfo.InvariantCulture);
        [BsonIgnore] public int FrecuenciasActivas => frecuencias.Count(f => f.activa);
        [BsonIgnore] public string EstadoTexto => activa ? "Activa" : "Inactiva";
    }

    public class RutaMetadata
    {
        [Required(ErrorMessage = "La tarifa es obligatoria.")]
        [Range(0.01, 100000, ErrorMessage = "La tarifa debe ser mayor que 0 y no superar 100000.")]
        [Display(Name = "Tarifa referencial")]
        public decimal tarifaReferencial { get; set; }

        [Display(Name = "Activa")]
        public bool activa { get; set; }
    }
}
