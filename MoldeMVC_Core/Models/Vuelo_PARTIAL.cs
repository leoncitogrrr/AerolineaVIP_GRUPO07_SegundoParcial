#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Vuelo: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(VueloMetadata))]
    public partial class Vuelo
    {
        [BsonIgnore] public string Codigo => "VIP" + idSql.ToString("D5");
        [BsonIgnore] public string rutaId => ruta.rutaId;
        [BsonIgnore] public int frecuenciaId => frecuencia.idSql;
        [BsonIgnore] public string? aeronaveId => aeronave?.aeronaveId;
        [BsonIgnore] public string RutaTexto => ruta.origen.codigoIATA + " → " + ruta.destino.codigoIATA;
        [BsonIgnore] public string FechaTexto => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        [BsonIgnore] public string AeronaveTexto => aeronave == null ? "Sin aeronave asignada" : aeronave.matricula + " · " + aeronave.fabricante + " " + aeronave.modelo;
    }

    public class VueloMetadata
    {
        [Display(Name = "Fecha")]
        [DataType(DataType.Date)]
        public DateTime fecha { get; set; }

        [Required(ErrorMessage = "Seleccione el estado.")]
        [Display(Name = "Estado")]
        public string estado { get; set; }
    }
}
