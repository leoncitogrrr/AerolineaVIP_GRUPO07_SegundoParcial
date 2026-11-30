using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Colección "compras": una compra por reserva; los pagos y comprobantes van EMBEBIDOS.
    // claveIdempotencia evita compras duplicadas por doble clic. Validaciones y cálculos: Compra_PARTIAL.cs
    [BsonIgnoreExtraElements]
    public partial class Compra
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;

        public int idSql { get; set; }

        [BsonRepresentation(BsonType.ObjectId)]
        public string reservaId { get; set; } = default!;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaCompra { get; set; }

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal importe { get; set; }

        public string moneda { get; set; } = "USD";

        public string estado { get; set; } = default!;

        public string claveIdempotencia { get; set; } = default!;

        public List<Pago> pagos { get; set; } = new();

        public List<Comprobante> comprobantes { get; set; } = new();
    }

    // Pago SIMULADO (embebido en la compra). Nunca se guarda el número completo ni el CVV.
    [BsonIgnoreExtraElements]
    public class Pago
    {
        public int idSql { get; set; }

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaPago { get; set; }

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal importe { get; set; }

        public string estado { get; set; } = default!;

        public string metodoPago { get; set; } = default!;

        public string marcaTarjeta { get; set; } = default!;

        public string ultimosCuatroDigitos { get; set; } = default!;

        public string? nombreTitular { get; set; }

        public string codigoOperacion { get; set; } = default!;

        public bool esSimulado { get; set; } = true;

        public string? mensajeResultado { get; set; }
    }

    // Comprobante académico (embebido): confirmación CNF-, factura académica ACAD- o nota de crédito NC-
    [BsonIgnoreExtraElements]
    public class Comprobante
    {
        public int idSql { get; set; }

        public string tipo { get; set; } = default!;

        public string numero { get; set; } = default!;

        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime fechaEmision { get; set; }

        public string estado { get; set; } = default!;

        // Solo en NOTA_CREDITO: valor devuelto según la política de reembolso
        [BsonIgnoreIfNull]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal? importe { get; set; }
    }
}
