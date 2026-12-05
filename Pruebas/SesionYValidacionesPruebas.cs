using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.AspNetCore.Http;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace AerolineaVIP.Pruebas;

// Sesión falsa en memoria: permite probar el borrador de la reserva sin levantar el servidor web
public class SesionFalsa : ISession
{
    public Dictionary<string, byte[]> Datos { get; } = new();

    public bool IsAvailable => true;
    public string Id => "sesion-de-prueba";
    public IEnumerable<string> Keys => Datos.Keys;
    public void Clear() => Datos.Clear();
    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Remove(string key) => Datos.Remove(key);
    public void Set(string key, byte[] value) => Datos[key] = value;
    public bool TryGetValue(string key, [NotNullWhen(true)] out byte[]? value) => Datos.TryGetValue(key, out value);
}

// Borrador de la reserva (sin serialización) y validaciones del servidor (RF-051)
public class SesionYValidacionesPruebas
{
    // ---------- Borrador en sesión: sin JSON ----------

    [Fact]
    public void Borrador_GuardaYLeeLaSeleccionDeAsientos()
    {
        var sesion = new SesionFalsa();

        BorradorReserva.GuardarSeleccion(sesion, "64b000000000000000000010", 2, new List<int> { 3, 4 });
        var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(sesion);

        Assert.Equal("64b000000000000000000010", vueloId);
        Assert.Equal(2, cantidad);
        Assert.Equal(new List<int> { 3, 4 }, asientos);
    }

    [Fact]
    public void Borrador_SinSeleccion_DevuelveVacio()
    {
        var (vueloId, cantidad, asientos) = BorradorReserva.LeerSeleccion(new SesionFalsa());

        Assert.Null(vueloId);
        Assert.Equal(0, cantidad);
        Assert.Empty(asientos);
    }

    [Fact]
    public void Borrador_GuardaYLeeLosPasajerosSinSerializar()
    {
        var sesion = new SesionFalsa();
        var ana = Datos.CrearPasajero("CEDULA", "0912345678", "Ana", "Pérez");
        ana.fechaNacimiento = new DateTime(1990, 5, 17);
        ana.correo = "ana@correo.com";
        var luis = Datos.CrearPasajero("PASAPORTE", "AB123456", "Luis", "Mora");

        BorradorReserva.GuardarPasajeros(sesion, new List<Pasajero> { ana, luis });
        var leidos = BorradorReserva.LeerPasajeros(sesion, 2);

        Assert.NotNull(leidos);
        Assert.Equal("0912345678", leidos![0].numeroDocumento);
        Assert.Equal(new DateTime(1990, 5, 17), leidos[0].fechaNacimiento);
        Assert.Equal("ana@correo.com", leidos[0].correo);
        Assert.Equal("PASAPORTE", leidos[1].tipoDocumentoCodigo);
        Assert.Null(leidos[1].fechaNacimiento);

        // Cada dato va en su propia clave de texto: nada de objetos serializados
        var textos = sesion.Datos.Where(kv => kv.Key.EndsWith("_nom") || kv.Key.EndsWith("_doc")).Select(kv => Encoding.UTF8.GetString(kv.Value));
        Assert.All(textos, t => Assert.DoesNotContain("{", t));
        Assert.DoesNotContain(sesion.Datos.Keys, k => k == "res_datos");
    }

    [Fact]
    public void Borrador_SiCambiaLaCantidadDePasajeros_NoDevuelveDatosViejos()
    {
        var sesion = new SesionFalsa();
        BorradorReserva.GuardarPasajeros(sesion, new List<Pasajero> { Datos.CrearPasajero() });

        Assert.Null(BorradorReserva.LeerPasajeros(sesion, 2));
    }

    [Fact]
    public void Borrador_ElegirOtrosAsientos_BorraLosPasajerosAnteriores()
    {
        var sesion = new SesionFalsa();
        BorradorReserva.GuardarSeleccion(sesion, "v1", 1, new List<int> { 1 });
        BorradorReserva.GuardarPasajeros(sesion, new List<Pasajero> { Datos.CrearPasajero() });

        BorradorReserva.GuardarSeleccion(sesion, "v1", 1, new List<int> { 2 });

        Assert.Null(BorradorReserva.LeerPasajeros(sesion, 1));
    }

    // ---------- CP-028 / RF-034: solicitud repetida ----------

    [Fact]
    [Trait("CP", "CP-028")]
    [Trait("Prioridad", "Critica")]
    public void CP028_LaClaveDeIdempotencia_EsLaMismaEnUnDobleClic()
    {
        var sesion = new SesionFalsa();

        var primera = BorradorReserva.ClaveIdempotencia(sesion);
        var segunda = BorradorReserva.ClaveIdempotencia(sesion);   // el usuario vuelve a presionar "Confirmar"

        Assert.False(string.IsNullOrEmpty(primera));
        Assert.Equal(primera, segunda);
    }

    [Fact]
    public void ClaveDeIdempotencia_CambiaDespuesDeUnConflicto()
    {
        var sesion = new SesionFalsa();
        var primera = BorradorReserva.ClaveIdempotencia(sesion);

        BorradorReserva.QuitarClave(sesion);

        Assert.NotEqual(primera, BorradorReserva.ClaveIdempotencia(sesion));
    }

    [Fact]
    public void LimpiarTodo_DejaLaSesionSinBorrador()
    {
        var sesion = new SesionFalsa();
        BorradorReserva.GuardarSeleccion(sesion, "v1", 1, new List<int> { 1 });
        BorradorReserva.GuardarPasajeros(sesion, new List<Pasajero> { Datos.CrearPasajero() });
        BorradorReserva.ClaveIdempotencia(sesion);

        BorradorReserva.LimpiarTodo(sesion);

        Assert.Empty(sesion.Datos);
    }

    // ---------- CP-027 / CP-014 / PU-08: datos obligatorios y formato (el servidor rechaza lo inválido) ----------

    private static List<ValidationResult> Validar(Pasajero p)
    {
        // Registra la clase de metadatos ([MetadataType]) para que Validator lea las Data Annotations igual que MVC
        TypeDescriptor.AddProviderTransparent(new AssociatedMetadataTypeTypeDescriptionProvider(typeof(Pasajero)), typeof(Pasajero));
        var resultados = new List<ValidationResult>();
        Validator.TryValidateObject(p, new ValidationContext(p), resultados, true);
        return resultados;
    }

    [Fact]
    [Trait("CP", "CP-014")]
    [Trait("PU", "PU-08")]
    [Trait("Prioridad", "Alta")]
    public void PU08_PasajeroSinCamposObligatorios_SeInformaElError()
    {
        var vacio = new Pasajero();   // sin tipo de documento, número, nombres ni apellidos

        var errores = Validar(vacio);

        Assert.Contains(errores, e => e.ErrorMessage == "Seleccione el tipo de documento.");
        Assert.Contains(errores, e => e.ErrorMessage == "El número de documento es obligatorio.");
        Assert.Contains(errores, e => e.ErrorMessage == "Los nombres son obligatorios.");
        Assert.Contains(errores, e => e.ErrorMessage == "Los apellidos son obligatorios.");
    }

    [Fact]
    [Trait("CP", "CP-027")]
    [Trait("Prioridad", "Critica")]
    public void CP027_NombreConNumeros_ElServidorLoRechaza()
    {
        var p = Datos.CrearPasajero(nombres: "Ana123");

        Assert.Contains(Validar(p), e => e.ErrorMessage == "Los nombres solo pueden contener letras y espacios.");
    }

    [Fact]
    public void PasajeroCompletoYValido_NoTieneErrores()
    {
        Assert.Empty(Validar(Datos.CrearPasajero()));
    }

    [Theory]
    [Trait("CP", "CP-027")]
    [InlineData("CEDULA", "091234567", "La cédula debe tener 10 dígitos.")]
    [InlineData("CEDULA", "09123456AB", "La cédula debe tener 10 dígitos.")]
    [InlineData("PASAPORTE", "AB1", "El pasaporte debe tener de 5 a 20 caracteres alfanuméricos.")]
    [InlineData("PASAPORTE", "AB-12345", "El pasaporte debe tener de 5 a 20 caracteres alfanuméricos.")]
    public void DocumentoConFormatoInvalido_SeRechaza(string tipo, string documento, string mensaje)
    {
        var p = Datos.CrearPasajero(tipo, documento);

        var errores = ReglasNegocio.ValidarFormatoPasajero(p, "pasajeros[0].", Datos.Hoy);

        Assert.Single(errores);
        Assert.Equal("pasajeros[0].numeroDocumento", errores[0].Campo);
        Assert.Equal(mensaje, errores[0].Mensaje);
    }

    [Fact]
    public void DocumentoValido_NoGeneraErrores()
    {
        Assert.Empty(ReglasNegocio.ValidarFormatoPasajero(Datos.CrearPasajero("CEDULA", "0912345678"), "", Datos.Hoy));
        Assert.Empty(ReglasNegocio.ValidarFormatoPasajero(Datos.CrearPasajero("PASAPORTE", "AB123456"), "", Datos.Hoy));
    }

    [Theory]
    [InlineData("1899-12-31")]
    [InlineData("2026-12-04")]    // mañana: fecha futura
    public void FechaDeNacimiento_AntiguaOFutura_SeRechaza(string fecha)
    {
        var p = Datos.CrearPasajero();
        p.fechaNacimiento = DateTime.Parse(fecha);

        var errores = ReglasNegocio.ValidarFormatoPasajero(p, "", Datos.Hoy);

        Assert.Contains(errores, e => e.Campo == "fechaNacimiento");
    }

    [Fact]
    public void Normalizar_RecortaEspaciosYPasaElDocumentoAMayusculas()
    {
        var p = Datos.CrearPasajero("PASAPORTE", "  ab123456 ", "  Ana ", " Pérez  ");

        ReglasNegocio.NormalizarPasajero(p);

        Assert.Equal("AB123456", p.numeroDocumento);
        Assert.Equal("Ana", p.nombres);
        Assert.Equal("Pérez", p.apellidos);
    }

    // ---------- Pago con tarjeta: validación del servidor ----------

    private static readonly string[] Metodos = { "TARJETA_CREDITO", "TARJETA_DEBITO" };
    private static readonly string[] Marcas = { "VISA", "MASTERCARD" };

    private static List<ErrorValidacion> ValidarTarjeta(string metodo = "TARJETA_CREDITO", string marca = "VISA", string numero = "4242424242424242",
                                                        string titular = "ANA PEREZ", string vence = "12/27", string cvv = "123")
    {
        return ReglasNegocio.ValidarTarjeta(metodo, marca, numero, titular, vence, cvv, Metodos, Marcas, Datos.Hoy);
    }

    [Fact]
    public void Tarjeta_ConTodosLosDatosCorrectos_NoTieneErrores()
    {
        Assert.Empty(ValidarTarjeta());
    }

    [Theory]
    [Trait("CP", "CP-027")]
    [InlineData("metodoPago", "BITCOIN", "VISA", "4242424242424242", "ANA PEREZ", "12/27", "123")]
    [InlineData("marcaTarjeta", "TARJETA_CREDITO", "XXXX", "4242424242424242", "ANA PEREZ", "12/27", "123")]
    [InlineData("numeroTarjeta", "TARJETA_CREDITO", "VISA", "4242", "ANA PEREZ", "12/27", "123")]
    [InlineData("nombreTitular", "TARJETA_CREDITO", "VISA", "4242424242424242", "A1", "12/27", "123")]
    [InlineData("cvv", "TARJETA_CREDITO", "VISA", "4242424242424242", "ANA PEREZ", "12/27", "12")]
    [InlineData("vencimiento", "TARJETA_CREDITO", "VISA", "4242424242424242", "ANA PEREZ", "13/27", "123")]
    public void Tarjeta_ConUnDatoInvalido_SeRechazaEseCampo(string campo, string metodo, string marca, string numero, string titular, string vence, string cvv)
    {
        var errores = ValidarTarjeta(metodo, marca, numero, titular, vence, cvv);

        Assert.Contains(errores, e => e.Campo == campo);
    }

    [Fact]
    public void Tarjeta_Vencida_SeRechaza()
    {
        // hoy es 3/12/2026: 11/26 venció el 30/11/2026; 12/26 vale hasta el 31/12/2026
        Assert.Contains(ValidarTarjeta(vence: "11/26"), e => e.Mensaje == "La tarjeta está vencida.");
        Assert.Empty(ValidarTarjeta(vence: "12/26"));
    }

    [Fact]
    public void NumeroDeTarjeta_SeLimpiaDeEspaciosYGuiones()
    {
        Assert.Equal("4242424242424242", ReglasNegocio.LimpiarNumeroTarjeta("4242 4242-4242 4242"));
        Assert.Equal("", ReglasNegocio.LimpiarNumeroTarjeta(null));
    }
}
