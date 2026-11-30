#pragma warning disable CS8618   // la clase de metadatos solo lleva atributos
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Clase parcial de Pasajero: Metadata Type (validaciones) y lógica de negocio (cálculos)
    [MetadataType(typeof(PasajeroMetadata))]
    public partial class Pasajero
    {
        // El formulario trabaja con el código (CEDULA / PASAPORTE); en Mongo se guarda el objeto tipoDocumento
        [BsonIgnore]
        public string tipoDocumentoCodigo
        {
            get => tipoDocumento?.codigo ?? "";
            set => tipoDocumento = new TipoDocumentoEmb
            {
                codigo = value,
                descripcion = value == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad"
            };
        }

        [BsonIgnore] public string NombreCompleto => nombres + " " + apellidos;

        [BsonIgnore] public string DocumentoTexto => (tipoDocumento == null ? "" : tipoDocumento.descripcion + ": ") + numeroDocumento;

        [BsonIgnore] public string FechaNacimientoTexto => fechaNacimiento == null ? "No registrada" : fechaNacimiento.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        [BsonIgnore] public string EdadTexto => CalcularEdad() == null ? "—" : CalcularEdad() + " años";

        [BsonIgnore] public string CorreoTexto => string.IsNullOrWhiteSpace(correo) ? "—" : correo;

        [BsonIgnore] public string TelefonoTexto => string.IsNullOrWhiteSpace(telefono) ? "—" : telefono;

        [BsonIgnore] public string RegistroTexto => fechaRegistro.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        private int? CalcularEdad()
        {
            if (fechaNacimiento == null) return null;
            var hoy = DateTime.Today;
            var edad = hoy.Year - fechaNacimiento.Value.Year;
            if (fechaNacimiento.Value.Date > hoy.AddYears(-edad)) edad--;
            return edad;
        }
    }

    public class PasajeroMetadata
    {
        [Required(ErrorMessage = "Seleccione el tipo de documento.")]
        [Display(Name = "Tipo de documento")]
        public string tipoDocumentoCodigo { get; set; }

        [Required(ErrorMessage = "El número de documento es obligatorio.")]
        [StringLength(20, ErrorMessage = "El número de documento no puede superar 20 caracteres.")]
        [Display(Name = "Número de documento")]
        public string numeroDocumento { get; set; }

        [Required(ErrorMessage = "Los nombres son obligatorios.")]
        [StringLength(100, ErrorMessage = "Los nombres no pueden superar 100 caracteres.")]
        [RegularExpression(@"^[A-Za-zÁÉÍÓÚÜÑáéíóúüñ ]+$", ErrorMessage = "Los nombres solo pueden contener letras y espacios.")]
        [Display(Name = "Nombres")]
        public string nombres { get; set; }

        [Required(ErrorMessage = "Los apellidos son obligatorios.")]
        [StringLength(100, ErrorMessage = "Los apellidos no pueden superar 100 caracteres.")]
        [RegularExpression(@"^[A-Za-zÁÉÍÓÚÜÑáéíóúüñ ]+$", ErrorMessage = "Los apellidos solo pueden contener letras y espacios.")]
        [Display(Name = "Apellidos")]
        public string apellidos { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Fecha de nacimiento")]
        public DateTime? fechaNacimiento { get; set; }

        [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
        [StringLength(256, ErrorMessage = "El correo no puede superar 256 caracteres.")]
        [Display(Name = "Correo")]
        public string? correo { get; set; }

        [RegularExpression(@"^[0-9 +]+$", ErrorMessage = "El teléfono solo admite dígitos, espacios y +.")]
        [StringLength(20, ErrorMessage = "El teléfono no puede superar 20 caracteres.")]
        [Display(Name = "Teléfono")]
        public string? telefono { get; set; }

        [Display(Name = "Fecha de registro")]
        public DateTime fechaRegistro { get; set; }
    }
}
