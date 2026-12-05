using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Pantalla 11: validación en el servidor de los datos de la tarjeta y pago simulado.
    // El número completo y el CVV NO se guardan ni se registran: solo se usan para validar.
    public class ServicioPagos
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioReservas _reservas;
        private readonly IReloj _reloj;

        public ServicioPagos(AerolineaMongoContext context, ServicioReservas reservas, IReloj reloj)
        {
            _context = context;
            _reservas = reservas;
            _reloj = reloj;
        }

        public async Task<List<Catalogo>> CatalogoVigenteAsync(string tipo)
        {
            var lista = await _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos).Find(c => c.tipo == tipo).ToListAsync();
            return lista.Where(c => c.Vigente).ToList();
        }

        // Datos de la pantalla de pago: contexto de la reserva y listas de métodos y marcas
        public async Task<Dictionary<string, object>> DatosPagoAsync(Reserva reserva)
        {
            var datos = await _reservas.ContextoAsync(new[] { reserva });
            datos["Metodos"] = await CatalogoVigenteAsync("MetodoPago");
            datos["Marcas"] = await CatalogoVigenteAsync("MarcaTarjeta");
            return datos;
        }

        // Normaliza, valida (RF-051) y, si todo es correcto, procesa el pago simulado. Reintentos no duplican el cobro (RF-034).
        public async Task<ResultadoPago> ProcesarPagoAsync(string reservaId, string? metodo, string? marca, string? numeroTarjeta,
                                                           string? nombreTitular, string? vencimiento, string? cvv, string actor)
        {
            var numero = ReglasNegocio.LimpiarNumeroTarjeta(numeroTarjeta);
            var titular = (nombreTitular ?? "").Trim().ToUpper();
            var codigo = (cvv ?? "").Trim();
            var vence = (vencimiento ?? "").Trim();

            var metodos = (await CatalogoVigenteAsync("MetodoPago")).Select(c => c.codigo).ToList();
            var marcas = (await CatalogoVigenteAsync("MarcaTarjeta")).Select(c => c.codigo).ToList();

            var errores = ReglasNegocio.ValidarTarjeta(metodo, marca, numero, titular, vence, codigo, metodos, marcas, _reloj.Ahora);
            if (errores.Count > 0)
                return new ResultadoPago { Errores = errores, Mensaje = "Revise los datos de la tarjeta." };

            return await _reservas.PagarAsync(reservaId, metodo!, marca!, numero, titular, actor);
        }
    }
}
