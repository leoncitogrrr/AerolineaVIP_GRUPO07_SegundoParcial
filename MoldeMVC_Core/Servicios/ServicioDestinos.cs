using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Resultado del cálculo (no es un ViewModel: no se guarda, solo se muestra)
    public class Destino
    {
        private static readonly string[] Nombres = { "", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo" };

        public string Codigo { get; set; } = "";
        public string Ciudad { get; set; } = "";
        public string? Escala { get; set; }
        public List<int> Dias { get; set; } = new();

        public string Texto => Ciudad + (Escala != null ? " (escala en " + Escala + ")" : "");

        // "Martes, jueves y sábado"
        public string DiasTexto
        {
            get
            {
                if (Dias.Count == 7) return "Todos los días";
                var n = Dias.Select(d => Nombres[d]).ToList();
                var t = n.Count == 1 ? n[0] : string.Join(", ", n.Take(n.Count - 1)) + " y " + n.Last();
                return char.ToUpper(t[0]) + t.Substring(1);
            }
        }
    }

    public class ServicioDestinos
    {
        private readonly AerolineaMongoContext _context;

        public ServicioDestinos(AerolineaMongoContext context)
        {
            _context = context;
        }

        public async Task<List<Destino>> DestinosDesdeAsync(string origenIata)
        {
            var aeropuertos = await _context.Coleccion<Aeropuerto>(AerolineaMongoContext.Colecciones.Aeropuertos)
                .Find(a => a.activo).ToListAsync();
            var porId = aeropuertos.ToDictionary(a => a._id);

            var rutasBd = await _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas)
                .Find(r => r.activa).ToListAsync();

            var rutas = rutasBd
                .Where(r => porId.ContainsKey(r.aeropuertoOrigenId) && porId.ContainsKey(r.aeropuertoDestinoId))
                .Select(r => new
                {
                    Origen = porId[r.aeropuertoOrigenId],
                    Destino = porId[r.aeropuertoDestinoId],
                    Dias = r.frecuencias.Where(f => f.activa).Select(f => f.diaSemana).Distinct().ToList()
                })
                .ToList();

            var destinos = new List<Destino>();

            // Rutas directas
            foreach (var r in rutas.Where(x => x.Origen.codigoIATA == origenIata && x.Dias.Any()))
            {
                destinos.Add(new Destino { Codigo = r.Destino.codigoIATA, Ciudad = r.Destino.localidad, Dias = r.Dias.OrderBy(d => d).ToList() });
            }

            // Con una escala el mismo día (RN-06: Galápagos por Guayaquil)
            foreach (var r1 in rutas.Where(x => x.Origen.codigoIATA == origenIata))
            {
                foreach (var r2 in rutas.Where(x => x.Origen._id == r1.Destino._id && x.Destino.codigoIATA != origenIata))
                {
                    if (destinos.Any(d => d.Codigo == r2.Destino.codigoIATA)) continue;

                    var dias = r1.Dias.Intersect(r2.Dias).OrderBy(d => d).ToList();
                    if (dias.Any())
                    {
                        destinos.Add(new Destino { Codigo = r2.Destino.codigoIATA, Ciudad = r2.Destino.localidad, Escala = r1.Destino.localidad, Dias = dias });
                    }
                }
            }

            return destinos.OrderBy(d => d.Escala != null).ThenBy(d => d.Ciudad).ToList();
        }
    }
}