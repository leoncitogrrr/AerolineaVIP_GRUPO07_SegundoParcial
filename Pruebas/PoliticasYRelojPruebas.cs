using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Moq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Models.Configuracion;
using MoldeMVC_Core.Servicios;

namespace AerolineaVIP.Pruebas;

// Pruebas con Moq: el reloj (IReloj) y MongoDB se simulan para no depender de la hora real ni de la base.
public class PoliticasYRelojPruebas
{
    private static Mock<IReloj> RelojEn(DateTime ahora)
    {
        var reloj = new Mock<IReloj>();
        reloj.Setup(r => r.Ahora).Returns(ahora);
        reloj.Setup(r => r.AhoraUtc).Returns(ahora.ToUniversalTime());
        return reloj;
    }

    // Salida del vuelo: sábado 5/12/2026 a las 08:00
    private static readonly DateTime Salida = new DateTime(2026, 12, 5, 8, 0, 0);

    // ---------- CP-019: cancelación y reembolso (100 % / 50 % / 0 %) ----------

    [Theory]
    [Trait("CP", "CP-019")]
    [InlineData("2026-12-03 08:00", 100)]   // 48 h antes
    [InlineData("2026-12-02 08:00", 100)]   // más de 48 h
    [InlineData("2026-12-03 20:00", 50)]    // 36 h antes
    [InlineData("2026-12-04 08:00", 50)]    // exactamente 24 h
    [InlineData("2026-12-04 09:00", 0)]     // 23 h: sin reembolso
    public void CP019_PorcentajeDeReembolso_SegunLaAnticipacion(string ahora, int esperado)
    {
        var reloj = RelojEn(DateTime.Parse(ahora));
        Assert.Equal(esperado, PoliticasAerolinea.PorcentajeReembolso(Salida, reloj.Object.Ahora));
    }

    [Fact]
    public void SalidaDelVuelo_SumaLaHoraDeLaFrecuenciaALaFecha()
    {
        var vuelo = Datos.CrearVuelo(new DateTime(2026, 12, 5), "08:00:00", "09:00:00");
        var frecuencia = Datos.Frecuencia(6, "08:00:00", "09:00:00");

        Assert.Equal(new DateTime(2026, 12, 5, 8, 0, 0), PoliticasAerolinea.Salida(vuelo, frecuencia));
    }

    // ---------- CP-020 / CP-021: ventana del check-in (abre 7 días antes, cierra 2 horas antes) ----------

    [Theory]
    [Trait("CP", "CP-020")]
    [InlineData("2026-11-28 08:00", false)]   // 7 días justos: ya abrió
    [InlineData("2026-12-04 08:00", false)]   // 24 h antes
    [InlineData("2026-12-05 05:59", false)]   // 2 h 1 min antes
    [InlineData("2026-11-27 08:00", true)]    // 8 días: todavía no abre
    [InlineData("2026-12-05 06:30", true)]    // 1 h 30 min: ya cerró
    public void CheckIn_VentanaDeTiempo(string ahora, bool debeRechazar)
    {
        var reloj = RelojEn(DateTime.Parse(ahora));
        var horas = (Salida - reloj.Object.Ahora).TotalHours;

        var motivo = ReglasNegocio.ValidarVentanaCheckIn(horas);

        Assert.Equal(debeRechazar, motivo != null);
    }

    [Fact]
    public void CheckIn_MensajesSegunElMotivo()
    {
        Assert.Equal("El check-in abre 7 días antes de la salida.", ReglasNegocio.ValidarVentanaCheckIn(200));
        Assert.Equal("El check-in cerró 2 horas antes de la salida.", ReglasNegocio.ValidarVentanaCheckIn(1));
        Assert.Null(ReglasNegocio.ValidarVentanaCheckIn(24));
    }

    // ---------- IVA 15 % incluido en el precio ----------

    [Fact]
    public void Iva_SeSeparaDelPrecioFinal()
    {
        var (subtotal, iva) = PoliticasAerolinea.SepararIva(115m);

        Assert.Equal(100m, subtotal);
        Assert.Equal(15m, iva);
    }

    [Fact]
    public void Reserva_MaximoSietePasajeros()
    {
        Assert.Equal(7, PoliticasAerolinea.MaximoPasajeros);
        Assert.True(ReglasNegocio.CantidadPasajerosValida(7));
        Assert.False(ReglasNegocio.CantidadPasajerosValida(8));
    }

    [Fact]
    public void SinCupo_MensajeSegunLosAsientosQueQuedan()
    {
        Assert.Null(ServicioSeleccion.MensajeSinCupo(3, 3));
        Assert.Equal("No quedan asientos disponibles en este vuelo.", ServicioSeleccion.MensajeSinCupo(0, 1));
        Assert.Equal("Solo quedan 1 asiento(s) y usted necesita 2.", ServicioSeleccion.MensajeSinCupo(1, 2));
    }

    // ---------- CP-032 / RF-049: la auditoría nunca rompe la operación ----------

    [Fact]
    [Trait("CP", "CP-032")]
    public async Task Auditoria_SiMongoFalla_NoLanzaExcepcionYRegistraUnAviso()
    {
        // MongoDB simulado: la inserción falla como si la base estuviera apagada
        var cliente = new Mock<IMongoClient>();
        var baseDatos = new Mock<IMongoDatabase>();
        var coleccion = new Mock<IMongoCollection<Auditoria>>();
        cliente.Setup(c => c.GetDatabase(It.IsAny<string>(), It.IsAny<MongoDatabaseSettings>())).Returns(baseDatos.Object);
        baseDatos.Setup(d => d.GetCollection<Auditoria>(It.IsAny<string>(), It.IsAny<MongoCollectionSettings>())).Returns(coleccion.Object);
        coleccion.Setup(c => c.InsertOneAsync(It.IsAny<Auditoria>(), It.IsAny<InsertOneOptions>(), It.IsAny<CancellationToken>()))
                 .ThrowsAsync(new TimeoutException("MongoDB apagado"));

        var contexto = new AerolineaMongoContext(cliente.Object, Options.Create(new MongoDbSettings { DatabaseName = "PruebasAerolinea" }));
        var logger = new Mock<ILogger<ServicioAuditoria>>();
        var servicio = new ServicioAuditoria(contexto, RelojEn(Datos.Hoy).Object, logger.Object);

        var excepcion = await Record.ExceptionAsync(() => servicio.RegistrarAsync("usuario-1", "CANCELAR_RESERVA", "Reserva", "64b000000000000000000099", ServicioAuditoria.Exito));

        Assert.Null(excepcion);
        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(),
            (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()), Times.AtLeastOnce());
    }
}
