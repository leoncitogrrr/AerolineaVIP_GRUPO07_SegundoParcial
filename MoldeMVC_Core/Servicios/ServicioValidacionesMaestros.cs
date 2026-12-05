using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Reglas de negocio de los CRUD de maestros (catálogos, aeropuertos, rutas, itinerarios, pasajeros).
    // Cada método devuelve el mensaje de error o null si la regla se cumple. Los controladores solo lo agregan a ModelState.
    public class ServicioValidacionesMaestros
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly IReloj _reloj;

        public ServicioValidacionesMaestros(AerolineaMongoContext context, ServicioVuelos vuelos, IReloj reloj)
        {
            _context = context;
            _vuelos = vuelos;
            _reloj = reloj;
        }

        public async Task<string?> CatalogoAsync(Catalogo m, string? idActual)
        {
            var col = _context.Coleccion<Catalogo>(AerolineaMongoContext.Colecciones.Catalogos);
            var repetido = await col.Find(x => x.tipo == m.tipo && x.codigo == m.codigo && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe ese código dentro del mismo tipo." : null;
        }

        public async Task<string?> AeropuertoAsync(Aeropuerto m, string? idActual)
        {
            // El código IATA no se puede repetir
            var col = _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos);
            var repetido = await col.Find(x => x.codigoIATA == m.codigoIATA && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un aeropuerto con ese código IATA." : null;
        }

        public async Task<string?> ItinerarioAsync(Itinerario m, string? idActual)
        {
            if (m.estado != "ACTIVO" && m.estado != "INACTIVO") return "Seleccione el estado.";
            var col = _context.Coleccion<Itinerario>(AerolineaMongoContext.Colecciones.Itinerarios);
            var repetido = await col.Find(x => x.referencia == m.referencia && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un itinerario con esa referencia." : null;
        }

        public async Task<string?> PasajeroAsync(Pasajero m, string? idActual)
        {
            // Formato del documento y de la fecha de nacimiento: las mismas reglas que usa la reserva
            var formato = ReglasNegocio.ValidarFormatoPasajero(m, "", _reloj.Ahora);
            if (formato.Count > 0) return formato[0].Mensaje;

            var tipo = m.tipoDocumentoCodigo;
            var col = _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros);
            var repetido = await col.Find(x => x.tipoDocumento!.codigo == tipo && x.numeroDocumento == m.numeroDocumento && x._id != idActual).AnyAsync();
            return repetido ? "Ya existe un pasajero con ese documento." : null;
        }

        // RF-048: los aeropuertos deben existir y la ruta no puede repetirse
        public async Task<string?> RutaAsync(string origenId, string destinoId, decimal tarifa, string? idActual)
        {
            if (string.IsNullOrEmpty(origenId) || string.IsNullOrEmpty(destinoId)) return "Seleccione origen y destino.";
            if (origenId == destinoId) return "El origen y el destino deben ser distintos.";
            if (tarifa <= 0 || tarifa > 100000) return "La tarifa debe ser mayor que 0 y no superar 100000.";

            var aeropuertos = await _vuelos.AeropuertosAsync();
            if (!aeropuertos.ContainsKey(origenId) || !aeropuertos.ContainsKey(destinoId)) return "El aeropuerto seleccionado no existe.";

            var col = _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas);
            var repetida = await col.Find(x => x.origen.aeropuertoId == origenId && x.destino.aeropuertoId == destinoId && x._id != idActual).AnyAsync();
            return repetida ? "Ya existe una ruta con ese origen y destino." : null;
        }
    }
}
