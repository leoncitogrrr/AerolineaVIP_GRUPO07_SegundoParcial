using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
 using MongoDB.Bson;

namespace MoldeMVC_Core.Servicios
{
    // Consultas compartidas de vuelos (búsqueda, disponibilidad, reservas...). Todo asíncrono.
    public class ServicioVuelos
    {
        private readonly AerolineaMongoContext _context;

        public ServicioVuelos(AerolineaMongoContext context)
        {
            _context = context;
        }

        public async Task<Dictionary<string, Ruta>> RutasAsync()
        {
            var lista = await _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas)
                .Find(FilterDefinition<Ruta>.Empty).ToListAsync();
            return lista.ToDictionary(r => r._id);
        }

        public async Task<Dictionary<string, Aeropuerto>> AeropuertosAsync()
        {
            var lista = await _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos)
                .Find(FilterDefinition<Aeropuerto>.Empty).ToListAsync();
            return lista.ToDictionary(a => a._id);
        }

        public async Task<Dictionary<string, Aeronave>> AeronavesAsync()
        {
            var lista = await _context.Coleccion<Aeronave>(AerolineaMongoContext.Colecciones.Aeronaves)
                .Find(FilterDefinition<Aeronave>.Empty).ToListAsync();
            return lista.ToDictionary(a => a._id);
        }

        // Cuántos asientos ocupa cada vuelo (asignaciones PENDIENTE o CONFIRMADA)
        public async Task<Dictionary<string, int>> OcupadosPorVueloAsync(IEnumerable<string> vueloIds)
        {
            var ids = vueloIds.Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<string, int>();

            var filtro = Builders<Asignacion>.Filter.And(
                Builders<Asignacion>.Filter.In(a => a.vueloId, ids),
                Builders<Asignacion>.Filter.In(a => a.estado, Asignacion.EstadosQueOcupan));

            var vuelosOcupados = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                .Find(filtro)
                .Project(a => a.vueloId)
                .ToListAsync();

            return vuelosOcupados.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        }

        // Un vuelo solo se opera/vende si está PROGRAMADO o CONFIRMADO
        public async Task<Vuelo?> VueloOperativoAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;

            var vuelo = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos)
                .Find(v => v._id == id).FirstOrDefaultAsync();

            if (vuelo == null || (vuelo.estado != "PROGRAMADO" && vuelo.estado != "CONFIRMADO")) return null;
            return vuelo;
        }

        public async Task<Aeronave?> AeronaveAsync(string? id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return await _context.Coleccion<Aeronave>(AerolineaMongoContext.Colecciones.Aeronaves)
                .Find(a => a._id == id).FirstOrDefaultAsync();
        }

        // Estado de los asientos que ocupan inventario: número de asiento -> OCUPADO (rojo) o RESERVADO (morado).
        // Los asientos que no aparecen están DISPONIBLES (verde).
        public async Task<Dictionary<int, string>> EstadosAsientosAsync(string vueloId)
        {
            var asignaciones = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                .Find(a => a.vueloId == vueloId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA"))
                .ToListAsync();

            var estados = new Dictionary<int, string>();
            foreach (var a in asignaciones)
            {
                estados[a.numeroAsiento] = a.estado == "CONFIRMADA" ? "OCUPADO" : "RESERVADO";
            }
            return estados;
        }
    }
}