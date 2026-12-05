using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace AerolineaVIP.Pruebas;

// Datos de prueba ficticios (enunciado 13.7.1): aeronave Embraer Phenom 300E de siete asientos y vuelos de ejemplo
public static class Datos
{
    // Jueves 3 de diciembre de 2026, 12:00 (hora de Ecuador)
    public static readonly DateTime Hoy = new DateTime(2026, 12, 3, 12, 0, 0);

    public static Aeronave Phenom(string matricula = "HC-VIP1", string estado = "DISPONIBLE")
    {
        var nave = new Aeronave
        {
            _id = "64b000000000000000000001",
            idSql = 1,
            matricula = matricula,
            estado = estado,
            modelo = new ModeloAeronave { idSql = 1, fabricante = "Embraer", nombre = "Phenom 300E", capacidadAsientos = 7 }
        };
        for (int i = 1; i <= 7; i++)
        {
            nave.asientos.Add(new AsientoAeronave
            {
                numeroAsiento = i,
                codigo = ((i + 1) / 2).ToString() + (i % 2 == 1 ? "A" : "B"),
                fila = (i + 1) / 2,
                lado = i % 2 == 1 ? "IZQUIERDA" : "DERECHA",
                ubicacion = "VENTANA"
            });
        }
        return nave;
    }

    public static FrecuenciaRuta Frecuencia(int dia, string salida = "08:00:00", string llegada = "09:00:00", bool activa = true)
    {
        return new FrecuenciaRuta { idSql = dia, diaSemana = dia, horaSalida = salida, horaLlegada = llegada, activa = activa };
    }

    public static Vuelo CrearVuelo(DateTime fecha, string salida = "08:00:00", string llegada = "09:00:00")
    {
        return new Vuelo
        {
            _id = "64b000000000000000000010",
            idSql = 1,
            fecha = fecha.Date,
            estado = "PROGRAMADO",
            ruta = new VueloRuta
            {
                rutaId = "64b000000000000000000020",
                tarifaReferencial = 115m,
                origen = new AeropuertoEmb { aeropuertoId = "UIO", codigoIATA = "UIO", nombre = "Mariscal Sucre", localidad = "Quito" },
                destino = new AeropuertoEmb { aeropuertoId = "GYE", codigoIATA = "GYE", nombre = "José Joaquín de Olmedo", localidad = "Guayaquil" }
            },
            frecuencia = new VueloFrecuencia { idSql = 1, diaSemana = ReglasNegocio.DiaSemana(fecha), horaSalida = salida, horaLlegada = llegada }
        };
    }

    public static Pasajero CrearPasajero(string tipo = "CEDULA", string documento = "0912345678", string nombres = "Ana", string apellidos = "Pérez")
    {
        var p = new Pasajero { numeroDocumento = documento, nombres = nombres, apellidos = apellidos };
        p.tipoDocumentoCodigo = tipo;
        return p;
    }

    public static Compra CrearCompra(string estado, params string[] estadosPagos)
    {
        var compra = new Compra { _id = "64b000000000000000000030", estado = estado, importe = 115m };
        foreach (var e in estadosPagos) compra.pagos.Add(new Pago { estado = e, importe = 115m, metodoPago = "TARJETA_CREDITO", marcaTarjeta = "VISA", ultimosCuatroDigitos = "4242", codigoOperacion = "SIM-1" });
        return compra;
    }
}
