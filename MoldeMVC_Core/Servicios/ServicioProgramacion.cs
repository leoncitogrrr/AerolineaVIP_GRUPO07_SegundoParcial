using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Reglas de programación (MOD-04/05/06): generación de vuelos, aeronaves sin superposición, itinerarios continuos y frecuencias.
    // Los controladores solo llaman a estos métodos: devuelven el mensaje de error (null = éxito).
    public class ServicioProgramacion
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _reservas;
        private readonly ServicioAuditoria _auditoria;
        private readonly IReloj _reloj;

        public ServicioProgramacion(AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas reservas, ServicioAuditoria auditoria, IReloj reloj)
        {
            _context = context;
            _vuelos = vuelos;
            _reservas = reservas;
            _auditoria = auditoria;
            _reloj = reloj;
        }

        private IMongoCollection<Vuelo> ColVuelos => _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);
        private IMongoCollection<Itinerario> ColItinerarios => _context.Coleccion<Itinerario>(AerolineaMongoContext.Colecciones.Itinerarios);
        private IMongoCollection<Ruta> ColRutas => _context.Coleccion<Ruta>(AerolineaMongoContext.Colecciones.Rutas);

        public static DateTime Utc(DateTime f) => DateTime.SpecifyKind(f.Date, DateTimeKind.Utc);

        private static (int Inicio, int Fin) Rango(FrecuenciaRuta f) => ReglasNegocio.Rango(f.horaSalida, f.horaLlegada);

        // La aeronave se copia dentro del vuelo (esquema embebido de la base)
        public static VueloAeronave? Embeber(Aeronave? a) => a == null ? null : new VueloAeronave
        {
            aeronaveId = a._id, matricula = a.matricula, modelo = a.modelo.nombre, fabricante = a.modelo.fabricante, capacidadAsientos = a.modelo.capacidadAsientos
        };

        // ---------- Generar vuelos (RF-011, RF-019) ----------

        // Crea los vuelos que faltan para las frecuencias activas y asigna la primera aeronave libre. Devuelve (creados, error).
        public async Task<(int Creados, string? Error)> GenerarVuelosAsync(DateTime desde, DateTime hasta, string actor)
        {
            desde = desde.Date; hasta = hasta.Date;
            if (hasta < desde || (hasta - desde).TotalDays > 366)
                return (0, "El rango de fechas no es válido (máximo 366 días).");
            if (desde < _reloj.Ahora.Date)
                return (0, "No se pueden generar vuelos en fechas pasadas.");

            var rutasDic = await _vuelos.RutasAsync();
            var rutas = rutasDic.Values.Where(r => r.activa).ToList();
            var aeronaves = (await _vuelos.AeronavesAsync()).Values.Where(a => a.estado == "DISPONIBLE").OrderBy(a => a.matricula).ToList();

            var desdeUtc = Utc(desde); var hastaUtc = Utc(hasta);
            var existentes = await ColVuelos.Find(v => v.fecha >= desdeUtc && v.fecha <= hastaUtc).ToListAsync();
            var todasFrec = rutasDic.Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
            int creados = 0;

            for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
            {
                int dow = ReglasNegocio.DiaSemana(dia);
                foreach (var ruta in rutas)
                {
                    foreach (var f in ruta.frecuencias.Where(x => x.activa && x.diaSemana == dow))
                    {
                        if (existentes.Any(v => v.frecuenciaId == f.idSql && v.fecha.Date == dia)) continue;

                        // Primera aeronave disponible sin traslape ese día (RNP-02)
                        var propio = Rango(f);
                        Aeronave? elegida = null;
                        foreach (var a in aeronaves)
                        {
                            bool choca = existentes.Any(v => v.aeronaveId == a._id && v.fecha.Date == dia && v.estado != "CANCELADO" &&
                                ReglasNegocio.Traslapan(propio, Rango(todasFrec[v.frecuenciaId])));
                            if (!choca) { elegida = a; break; }
                        }

                        var nuevo = await _reservas.InsertarAsync(AerolineaMongoContext.Colecciones.Vuelos, idSql => new Vuelo
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = idSql,
                            fecha = Utc(dia),
                            ruta = new VueloRuta { rutaId = ruta._id, tarifaReferencial = ruta.tarifaReferencial, origen = ruta.origen, destino = ruta.destino },
                            frecuencia = new VueloFrecuencia { idSql = f.idSql, diaSemana = f.diaSemana, horaSalida = f.horaSalida, horaLlegada = f.horaLlegada },
                            aeronave = Embeber(elegida),
                            estado = "PROGRAMADO"
                        });
                        existentes.Add(nuevo);
                        creados++;
                    }
                }
            }

            await _auditoria.RegistrarAsync(actor, "GENERAR_VUELOS", "Vuelo", null, ServicioAuditoria.Exito, creados + " vuelo(s) entre " + desde.ToString("yyyy-MM-dd") + " y " + hasta.ToString("yyyy-MM-dd"));
            return (creados, null);
        }

        // ---------- Conflictos de aeronave (RF-047) ----------

        public async Task<List<(Vuelo A, Vuelo B)>> ConflictosAsync(DateTime desde, DateTime hasta)
        {
            var conflictos = new List<(Vuelo A, Vuelo B)>();
            var rutas = await _vuelos.RutasAsync();
            var frec = rutas.Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
            var dUtc = Utc(desde); var hUtc = Utc(hasta);
            var vuelos = await ColVuelos.Find(v => v.fecha >= dUtc && v.fecha <= hUtc && v.aeronave != null && v.estado != "CANCELADO").ToListAsync();

            foreach (var grupo in vuelos.GroupBy(v => new { v.aeronaveId, v.fecha }))
            {
                var lista = grupo.ToList();
                for (int i = 0; i < lista.Count; i++)
                    for (int j = i + 1; j < lista.Count; j++)
                    {
                        if (ReglasNegocio.Traslapan(Rango(frec[lista[i].frecuenciaId]), Rango(frec[lista[j].frecuenciaId])))
                            conflictos.Add((lista[i], lista[j]));
                    }
            }
            return conflictos;
        }

        // ---------- Editar un vuelo: aeronave y estado (RNP-01, RNP-02, RF-019, RF-020, RF-047) ----------

        // Valida y guarda. Devuelve el mensaje de error o null si se guardó.
        public async Task<string?> EditarVueloAsync(string id, string? aeronaveId, string estado, string actor)
        {
            var vuelo = await ColVuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null) return "El vuelo no existe.";
            if (vuelo.estado == "COMPLETADO") return "No se pueden modificar vuelos COMPLETADOS.";

            aeronaveId = string.IsNullOrEmpty(aeronaveId) ? null : aeronaveId;
            string? error = null;
            var rutas = await _vuelos.RutasAsync();
            var frecuencia = rutas[vuelo.rutaId].frecuencias.First(f => f.idSql == vuelo.frecuenciaId);
            Aeronave? nave = null;

            if (!ReglasNegocio.EstadosVuelo.Contains(estado)) error = "Seleccione un estado válido.";

            if (error == null && aeronaveId != null)
            {
                nave = await _vuelos.AeronaveAsync(aeronaveId);
                if (nave == null) error = "La aeronave seleccionada no existe.";                                             // RF-048
                else if (!ReglasNegocio.AeronaveAsignable(nave.estado, aeronaveId == vuelo.aeronaveId))
                    error = "La aeronave " + nave.matricula + " no está disponible y no recibe nuevas asignaciones.";        // RF-020
                else if (estado != "CANCELADO")
                {
                    // RNP-02: sin superposición horaria de la misma aeronave
                    var mismos = await ColVuelos.Find(v => v.aeronave!.aeronaveId == aeronaveId && v.fecha == vuelo.fecha && v._id != id && v.estado != "CANCELADO").ToListAsync();
                    var frecuencias = rutas.Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
                    var propio = Rango(frecuencia);
                    foreach (var otro in mismos)
                    {
                        var fo = frecuencias[otro.frecuenciaId];
                        if (ReglasNegocio.Traslapan(propio, Rango(fo)))
                        {
                            error = "La aeronave " + nave.matricula + " ya tiene un vuelo entre " + fo.horaSalida.Substring(0, 5) + " y " + fo.horaLlegada.Substring(0, 5) + ". No se guardó la asignación.";
                            break;
                        }
                    }
                }
            }

            // RNP-01: un vuelo sin aeronave no puede quedar CONFIRMADO
            if (error == null && aeronaveId == null && estado == "CONFIRMADO") error = "Asigne una aeronave antes de confirmar el vuelo.";

            // No cancelar ni quitar la aeronave mientras existan asientos reservados o confirmados
            if (error == null && (estado == "CANCELADO" || (aeronaveId == null && vuelo.aeronaveId != null)))
            {
                var ocupados = (await _vuelos.OcupadosPorVueloAsync(new[] { id })).GetValueOrDefault(id);
                if (ocupados > 0) error = "El vuelo tiene " + ocupados + " asiento(s) reservados o confirmados. Cancele esas reservas antes.";
            }

            if (error != null)
            {
                await _auditoria.RegistrarAsync(actor, "EDITAR_VUELO", "Vuelo", id, ServicioAuditoria.Rechazado, error);
                return error;
            }

            await ColVuelos.UpdateOneAsync(v => v._id == id, Builders<Vuelo>.Update.Set(v => v.aeronave, Embeber(nave)).Set(v => v.estado, estado));
            await _auditoria.RegistrarAsync(actor, "EDITAR_VUELO", "Vuelo", id, ServicioAuditoria.Exito, "Estado " + estado + (nave == null ? ", sin aeronave" : ", aeronave " + nave.matricula));
            return null;
        }

        // ---------- Itinerarios (RF-052, PU-03) ----------

        // Agrega un tramo respetando la continuidad. Devuelve el error o null.
        public async Task<string?> AgregarTramoAsync(string itinerarioId, string? vueloId, string actor)
        {
            var it = await ColItinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
            if (it == null) return "El itinerario no existe.";

            var vuelo = string.IsNullOrEmpty(vueloId) || !ObjectId.TryParse(vueloId, out _) ? null : await ColVuelos.Find(v => v._id == vueloId).FirstOrDefaultAsync();
            if (vuelo == null) return "Seleccione un vuelo.";                                                              // RF-048
            if (it.tramos.Any(t => t.vueloId == vueloId)) return "El vuelo ya está en el itinerario.";

            var ultimo = it.tramos.OrderBy(t => t.orden).LastOrDefault();
            if (ultimo != null)
            {
                var anterior = await ColVuelos.Find(v => v._id == ultimo.vueloId).FirstAsync();
                var llegada = anterior.fecha.Date.Add(TimeSpan.Parse(anterior.frecuencia.horaLlegada));
                var salida = vuelo.fecha.Date.Add(TimeSpan.Parse(vuelo.frecuencia.horaSalida));
                var motivo = ReglasNegocio.ValidarContinuidad(anterior.ruta.destino.aeropuertoId, vuelo.ruta.origen.aeropuertoId, llegada, salida);
                if (motivo != null)
                {
                    await _auditoria.RegistrarAsync(actor, "AGREGAR_TRAMO", "Itinerario", itinerarioId, ServicioAuditoria.Rechazado, motivo);
                    return motivo;
                }
            }

            // idSql del tramo: único entre todos los itinerarios
            var maximo = await ColItinerarios.AsQueryable().SelectMany(i => i.tramos).Select(t => t.idSql).OrderByDescending(x => x).Take(1).ToListAsync();
            var nuevo = new TramoItinerario { idSql = (maximo.Count == 0 ? 0 : maximo[0]) + 1, orden = it.tramos.Count + 1, vueloId = vueloId! };
            await ColItinerarios.UpdateOneAsync(i => i._id == itinerarioId, Builders<Itinerario>.Update.Push(i => i.tramos, nuevo));
            await _auditoria.RegistrarAsync(actor, "AGREGAR_TRAMO", "Itinerario", itinerarioId, ServicioAuditoria.Exito, vuelo.Codigo);
            return null;
        }

        // ---------- Frecuencias de una ruta (RF-011) ----------

        public async Task<string?> AgregarFrecuenciaAsync(string rutaId, int diaSemana, string? horaSalida, string? horaLlegada, string actor)
        {
            var ruta = await ColRutas.Find(r => r._id == rutaId).FirstOrDefaultAsync();
            if (ruta == null) return "La ruta no existe.";

            var error = ReglasNegocio.ValidarFrecuencia(diaSemana, horaSalida, horaLlegada, ruta.frecuencias);
            if (error != null) return error;

            // idSql de frecuencia: único entre todas las rutas
            var todas = await ColRutas.Find(FilterDefinition<Ruta>.Empty).ToListAsync();
            int siguiente = todas.SelectMany(r => r.frecuencias).Select(f => f.idSql).DefaultIfEmpty(0).Max() + 1;
            var nueva = new FrecuenciaRuta { idSql = siguiente, diaSemana = diaSemana, horaSalida = horaSalida + ":00", horaLlegada = horaLlegada + ":00", activa = true };
            await ColRutas.UpdateOneAsync(r => r._id == rutaId, Builders<Ruta>.Update.Push(r => r.frecuencias, nueva));
            await _auditoria.RegistrarAsync(actor, "AGREGAR_FRECUENCIA", "Ruta", rutaId, ServicioAuditoria.Exito);
            return null;
        }
    }
}
