using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Reglas de negocio fijas del proyecto (RN) en un solo lugar
    public static class PoliticasAerolinea
    {
        public const decimal PorcentajeIva = 0.15m;          // IVA 15 % (los precios ya lo incluyen)
        public const int HorasRetencionReserva = 24;         // reserva PENDIENTE
        public const int MaximoPasajeros = 7;                // RN-03
        public const int HorasAperturaCheckIn = 168;         // 7 días antes
        public const int HorasCierreCheckIn = 2;             // 2 h antes

        // Fecha y hora de salida (hora local de Ecuador): fecha del vuelo + hora de la frecuencia
        public static DateTime Salida(Vuelo vuelo, FrecuenciaRuta frecuencia)
        {
            return vuelo.fecha.Date.Add(TimeSpan.Parse(frecuencia.horaSalida));
        }

        // Porcentaje de reembolso: 100 % con 48 h o más, 50 % entre 24 y 48 h, 0 % con menos de 24 h
        public static int PorcentajeReembolso(DateTime salida, DateTime ahora)
        {
            var horas = (salida - ahora).TotalHours;
            if (horas >= 48) return 100;
            if (horas >= 24) return 50;
            return 0;
        }

        // Precio incluye IVA: se separa subtotal e IVA solo para mostrarlos
        public static (decimal Subtotal, decimal Iva) SepararIva(decimal total)
        {
            var subtotal = Math.Round(total / (1 + PorcentajeIva), 2);
            return (subtotal, total - subtotal);
        }

        public static string Dinero(decimal valor) => "USD " + valor.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
    }
}
