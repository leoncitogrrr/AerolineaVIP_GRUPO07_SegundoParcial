namespace MoldeMVC_Core.Servicios
{
    // Reloj del sistema como interfaz: en las pruebas XUnit se reemplaza con Moq para simular la fecha y la hora
    public interface IReloj
    {
        DateTime Ahora { get; }       // hora local de Ecuador (salidas de vuelos)
        DateTime AhoraUtc { get; }    // fechas guardadas en MongoDB
    }

    public class RelojSistema : IReloj
    {
        public DateTime Ahora => DateTime.Now;
        public DateTime AhoraUtc => DateTime.UtcNow;
    }
}
