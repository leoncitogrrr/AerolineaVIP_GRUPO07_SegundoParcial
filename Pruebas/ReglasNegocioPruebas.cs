using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace AerolineaVIP.Pruebas;

// Pruebas unitarias PU-01 a PU-07 del enunciado (13.3) y casos críticos de la matriz (13.7) que no necesitan base de datos.
public class ReglasNegocioPruebas
{
    // ---------- PU-01 / CP-009: capacidad de siete asientos ----------

    [Theory]
    [Trait("CP", "CP-009")]
    [Trait("PU", "PU-01")]
    [Trait("Prioridad", "Critica")]
    [InlineData(7, 0, 7, true)]     // exactamente siete: se acepta
    [InlineData(7, 0, 8, false)]    // octava ocupación: se rechaza
    [InlineData(7, 6, 1, true)]     // último asiento libre
    [InlineData(7, 6, 2, false)]    // pide dos y solo queda uno
    [InlineData(7, 7, 1, false)]    // vuelo lleno
    [InlineData(7, 0, 0, false)]    // cero pasajeros no es una reserva
    public void PU01_HayCupo_RechazaOcuparMasDeLaCapacidad(int capacidad, int ocupados, int solicitados, bool esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.HayCupo(capacidad, ocupados, solicitados));
    }

    // ---------- PU-02 / CP-006: día de operación ----------

    [Fact]
    [Trait("CP", "CP-006")]
    [Trait("PU", "PU-02")]
    [Trait("Prioridad", "Critica")]
    public void PU02_RutaGuayaquil_SoloOperaMartesJuevesYSabado()
    {
        var frecuencias = new List<FrecuenciaRuta> { Datos.Frecuencia(2), Datos.Frecuencia(4), Datos.Frecuencia(6) };

        Assert.True(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 8), frecuencias));    // martes
        Assert.True(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 3), frecuencias));    // jueves
        Assert.True(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 5), frecuencias));    // sábado
        Assert.False(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 7), frecuencias));   // lunes: no opera
        Assert.False(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 6), frecuencias));   // domingo: no opera
    }

    [Fact]
    [Trait("CP", "CP-006")]
    [Trait("Prioridad", "Critica")]
    public void PU02_FrecuenciaInactiva_NoCuentaComoDiaDeOperacion()
    {
        var frecuencias = new List<FrecuenciaRuta> { Datos.Frecuencia(2, activa: false) };
        Assert.False(ReglasNegocio.EsDiaDeOperacion(new DateTime(2026, 12, 8), frecuencias));
    }

    [Theory]
    [InlineData("2026-12-07", 1)]   // lunes
    [InlineData("2026-12-08", 2)]
    [InlineData("2026-12-12", 6)]   // sábado
    [InlineData("2026-12-13", 7)]   // domingo
    public void DiaSemana_EmpiezaEnLunesYTerminaEnDomingo(string fecha, int esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.DiaSemana(DateTime.Parse(fecha)));
    }

    // ---------- PU-03 / CP-008: continuidad de tramos ----------

    [Fact]
    [Trait("PU", "PU-03")]
    public void PU03_ConexionQueNoCoincide_EsRechazada()
    {
        var llegada = new DateTime(2026, 12, 6, 9, 0, 0);
        var salida = new DateTime(2026, 12, 6, 10, 0, 0);

        var error = ReglasNegocio.ValidarContinuidad("GYE", "UIO", llegada, salida);   // llega a GYE pero el siguiente sale de UIO

        Assert.NotNull(error);
        Assert.Contains("aeropuerto", error);
    }

    [Fact]
    [Trait("PU", "PU-03")]
    public void PU03_TramoQueSaleAntesDeLaLlegadaAnterior_EsRechazado()
    {
        var llegada = new DateTime(2026, 12, 6, 9, 0, 0);
        var salida = new DateTime(2026, 12, 6, 8, 30, 0);

        Assert.NotNull(ReglasNegocio.ValidarContinuidad("GYE", "GYE", llegada, salida));
    }

    [Fact]
    [Trait("CP", "CP-008")]
    [Trait("Prioridad", "Critica")]
    public void CP008_GalapagosConEscala_CuatroTramosContinuosSonAceptados()
    {
        // Domingo 6/12/2026: UIO→GYE, GYE→GPS, GPS→GYE, GYE→UIO (datos de prueba)
        var domingo = new DateTime(2026, 12, 6);
        var tramos = new[]
        {
            (Origen: "UIO", Destino: "GYE", Sale: domingo.AddHours(6),  Llega: domingo.AddHours(7)),
            (Origen: "GYE", Destino: "GPS", Sale: domingo.AddHours(8),  Llega: domingo.AddHours(10)),
            (Origen: "GPS", Destino: "GYE", Sale: domingo.AddHours(11), Llega: domingo.AddHours(13)),
            (Origen: "GYE", Destino: "UIO", Sale: domingo.AddHours(14), Llega: domingo.AddHours(15))
        };

        for (int i = 1; i < tramos.Length; i++)
        {
            var error = ReglasNegocio.ValidarContinuidad(tramos[i - 1].Destino, tramos[i].Origen, tramos[i - 1].Llega, tramos[i].Sale);
            Assert.Null(error);
        }
    }

    // ---------- PU-04 / CP-012: asientos ----------

    [Theory]
    [Trait("PU", "PU-04")]
    [InlineData(1, true)]
    [InlineData(7, true)]
    [InlineData(0, false)]
    [InlineData(8, false)]
    [InlineData(-3, false)]
    public void PU04_AsientoInexistente_NoSeAcepta(int numero, bool esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.AsientoValido(Datos.Phenom(), numero));
    }

    [Fact]
    [Trait("CP", "CP-012")]
    [Trait("Prioridad", "Critica")]
    public void CP012_AsientoYaOcupado_SeRechazaLaSegundaAsignacion()
    {
        var nave = Datos.Phenom();
        var ocupados = new Dictionary<int, string> { [3] = "OCUPADO" };

        var error = ReglasNegocio.ValidarSeleccionAsientos(nave, 1, new List<int> { 3 }, ocupados);

        Assert.NotNull(error);
        Assert.Contains("acaba de ser ocupado", error);
    }

    [Fact]
    [Trait("CP", "CP-012")]
    public void SeleccionDeAsientos_LibresYDistintos_EsValida()
    {
        var error = ReglasNegocio.ValidarSeleccionAsientos(Datos.Phenom(), 2, new List<int> { 1, 2 }, new Dictionary<int, string>());
        Assert.Null(error);
    }

    [Fact]
    public void SeleccionDeAsientos_MismoAsientoParaDosPasajeros_SeRechaza()
    {
        var error = ReglasNegocio.ValidarSeleccionAsientos(Datos.Phenom(), 2, new List<int> { 4, 4 }, new Dictionary<int, string>());
        Assert.Equal("No se permite el mismo asiento para dos pasajeros.", error);
    }

    [Fact]
    public void SeleccionDeAsientos_FaltaUnAsiento_SeRechaza()
    {
        var error = ReglasNegocio.ValidarSeleccionAsientos(Datos.Phenom(), 3, new List<int> { 1, 2 }, new Dictionary<int, string>());
        Assert.Equal("Falta asignar el asiento de todos los pasajeros.", error);
    }

    [Fact]
    public void SeleccionDeAsientos_AsientoQueNoExiste_SeRechaza()
    {
        var error = ReglasNegocio.ValidarSeleccionAsientos(Datos.Phenom(), 1, new List<int> { 9 }, new Dictionary<int, string>());
        Assert.Equal("Uno de los asientos no existe en la aeronave.", error);
    }

    // ---------- PU-05: estado de la reserva ----------

    [Theory]
    [Trait("PU", "PU-05")]
    [InlineData("PENDIENTE", "CONFIRMADA", true)]
    [InlineData("PENDIENTE", "EXPIRADA", true)]
    [InlineData("PENDIENTE", "CANCELADA", true)]
    [InlineData("CONFIRMADA", "CANCELADA", true)]
    [InlineData("CONFIRMADA", "PENDIENTE", false)]    // no se vuelve atrás
    [InlineData("CONFIRMADA", "EXPIRADA", false)]
    [InlineData("EXPIRADA", "CONFIRMADA", false)]     // una reserva vencida no se puede pagar
    [InlineData("CANCELADA", "CONFIRMADA", false)]
    [InlineData("CANCELADA", "CANCELADA", false)]
    public void PU05_TransicionesDeReserva(string desde, string hacia, bool esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.TransicionReservaPermitida(desde, hacia));
    }

    // ---------- PU-06 / CP-017 / CP-018: estado del pago ----------

    [Fact]
    [Trait("CP", "CP-018")]
    [Trait("PU", "PU-06")]
    [Trait("Prioridad", "Critica")]
    public void PU06_PagoRechazado_NoSePresentaComoPagado()
    {
        Assert.False(ReglasNegocio.CompraPagada(Datos.CrearCompra("PENDIENTE", "RECHAZADO")));
        Assert.False(ReglasNegocio.CompraPagada(Datos.CrearCompra("PAGADA", "RECHAZADO")));   // estado incoherente: sin pago aprobado no cuenta
    }

    [Fact]
    [Trait("CP", "CP-017")]
    [Trait("Prioridad", "Critica")]
    public void CP017_PagoAprobado_LaCompraQuedaPagada()
    {
        Assert.True(ReglasNegocio.CompraPagada(Datos.CrearCompra("PAGADA", "RECHAZADO", "APROBADO")));   // un rechazo previo y luego un pago aprobado
    }

    [Theory]
    [Trait("CP", "CP-018")]
    [InlineData("0000", true)]      // la simulación rechaza las tarjetas que terminan en 0000
    [InlineData("4242", false)]
    [InlineData("1111", false)]
    public void PagoSimulado_RechazaTarjetasQueTerminanEnCeros(string ultimos, bool rechazado)
    {
        Assert.Equal(rechazado, ReglasNegocio.PagoSimuladoRechazado(ultimos));
    }

    // ---------- PU-07 / CP-004: permisos ----------

    [Fact]
    [Trait("CP", "CP-004")]
    [Trait("PU", "PU-07")]
    [Trait("Prioridad", "Critica")]
    public void PU07_AccionFueraDelRol_EsDenegada()
    {
        var permisosCounter = new[] { "Pasajeros.Ver", "Pasajeros.Crear", "Pasajeros.Actualizar" };

        Assert.True(ReglasNegocio.PermisoConcedido(false, permisosCounter, "Pasajeros", "Ver"));
        Assert.False(ReglasNegocio.PermisoConcedido(false, permisosCounter, "Aeropuertos", "Crear"));
        Assert.False(ReglasNegocio.PermisoConcedido(false, permisosCounter, "Pasajeros", "Eliminar"));
    }

    [Fact]
    public void PU07_Superusuario_SiempreTienePermiso()
    {
        Assert.True(ReglasNegocio.PermisoConcedido(true, Array.Empty<string>(), "Aeropuertos", "Eliminar"));
    }

    // ---------- CP-010 / CP-011 / RF-047: aeronaves ----------

    [Theory]
    [Trait("CP", "CP-010")]
    [Trait("Prioridad", "Critica")]
    [InlineData("08:00", "09:00", "08:30", "09:30", true)]     // se solapan
    [InlineData("08:00", "09:00", "09:00", "10:00", false)]    // uno termina cuando empieza el otro
    [InlineData("08:00", "12:00", "09:00", "10:00", true)]     // uno contiene al otro
    [InlineData("08:00", "09:00", "13:00", "14:00", false)]
    public void CP010_AeronaveConHorarioSolapado_SeRechaza(string s1, string l1, string s2, string l2, bool traslapan)
    {
        var a = ReglasNegocio.Rango(s1 + ":00", l1 + ":00");
        var b = ReglasNegocio.Rango(s2 + ":00", l2 + ":00");
        Assert.Equal(traslapan, ReglasNegocio.Traslapan(a, b));
    }

    [Theory]
    [Trait("CP", "CP-011")]
    [Trait("Prioridad", "Critica")]
    [InlineData("DISPONIBLE", false, true)]
    [InlineData("MANTENIMIENTO", false, false)]     // no disponible: no recibe asignaciones nuevas
    [InlineData("MANTENIMIENTO", true, true)]       // la que ya tenía el vuelo se conserva
    public void CP011_AeronaveNoDisponible_NoSeAsigna(string estado, bool yaAsignada, bool esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.AeronaveAsignable(estado, yaAsignada));
    }

    // ---------- CP-021 / RF-033: acceso a lo ajeno ----------

    [Theory]
    [Trait("CP", "CP-021")]
    [Trait("Prioridad", "Critica")]
    [InlineData("usuario-1", "usuario-1", false, true)]    // su propia reserva
    [InlineData("usuario-1", "usuario-2", false, false)]   // reserva ajena: se deniega
    [InlineData("usuario-1", "counter-1", true, true)]     // el counter atiende a cualquiera
    public void CP021_CheckInYComprobantes_SoloDelDuenioOCounter(string duenio, string actual, bool esCounter, bool esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.PuedeAcceder(duenio, actual, esCounter));
    }

    // ---------- Frecuencias ----------

    [Fact]
    public void Frecuencia_Valida_NoTieneError()
    {
        Assert.Null(ReglasNegocio.ValidarFrecuencia(2, "08:00", "09:30", new List<FrecuenciaRuta>()));
    }

    [Theory]
    [InlineData(0, "08:00", "09:00", "Seleccione un día de la semana.")]
    [InlineData(8, "08:00", "09:00", "Seleccione un día de la semana.")]
    [InlineData(2, "8:00", "09:00", "Las horas deben tener el formato HH:mm.")]
    [InlineData(2, "08:00", "25:00", "Las horas deben tener el formato HH:mm.")]
    [InlineData(2, "10:00", "09:00", "La hora de llegada debe ser posterior a la de salida.")]
    public void Frecuencia_Invalida_DevuelveElMotivo(int dia, string salida, string llegada, string esperado)
    {
        Assert.Equal(esperado, ReglasNegocio.ValidarFrecuencia(dia, salida, llegada, new List<FrecuenciaRuta>()));
    }

    [Fact]
    public void Frecuencia_RepetidaEnElMismoDiaYHora_SeRechaza()
    {
        var existentes = new List<FrecuenciaRuta> { Datos.Frecuencia(2, "08:00:00", "09:00:00") };
        Assert.Equal("Ya existe una frecuencia para ese día y hora de salida.", ReglasNegocio.ValidarFrecuencia(2, "08:00", "09:30", existentes));
    }
}
