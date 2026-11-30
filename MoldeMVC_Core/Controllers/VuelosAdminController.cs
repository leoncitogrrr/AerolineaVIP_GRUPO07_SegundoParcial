using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 18: programación de vuelos (por fecha, frecuencias e itinerarios)
    [Authorize(Roles = RolesSistema.SoloGestion)]
    [AutorizarModulo("Vuelos")]
    public class VuelosAdminController : Controller
    {
        private readonly ILogger<VuelosAdminController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _servicio;

        public VuelosAdminController(ILogger<VuelosAdminController> logger, AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas servicio)
        {
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _servicio = servicio;
        }

        private IMongoCollection<Vuelo> ColVuelos => _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);

        private static DateTime Utc(DateTime f) => DateTime.SpecifyKind(f.Date, DateTimeKind.Utc);

        // Rango horario de un vuelo en minutos desde la medianoche
        private static (int Inicio, int Fin) Rango(FrecuenciaRuta f) => ((int)TimeSpan.Parse(f.horaSalida).TotalMinutes, (int)TimeSpan.Parse(f.horaLlegada).TotalMinutes);

        // GET: /VuelosAdmin?tab=vuelos&desde=2026-11-30&hasta=2026-12-20&rutaId=&estado=
        public async Task<IActionResult> Index(string? tab, DateTime? desde, DateTime? hasta, string? rutaId, string? estado)
        {
            tab = tab == "frecuencias" || tab == "itinerarios" ? tab : "vuelos";
            var d = (desde ?? DateTime.Today).Date;
            var h = (hasta ?? d.AddDays(30)).Date;

            ViewBag.Tab = tab; ViewBag.Desde = d; ViewBag.Hasta = h; ViewBag.RutaId = rutaId ?? ""; ViewBag.Estado = estado ?? "";
            ViewBag.Rutas = new Dictionary<string, Ruta>();
            ViewBag.AeropuertosDic = new Dictionary<string, Aeropuerto>();
            ViewBag.Aeronaves = new Dictionary<string, Aeronave>();
            ViewBag.Itinerarios = new List<Itinerario>();
            ViewBag.Tramos = new Dictionary<string, int>();

            try
            {
                ViewBag.Rutas = await _vuelos.RutasAsync();
                ViewBag.AeropuertosDic = await _vuelos.AeropuertosAsync();
                ViewBag.Aeronaves = await _vuelos.AeronavesAsync();

                if (tab == "itinerarios")
                {
                    ViewBag.Itinerarios = await _context.Coleccion<Itinerario>(AerolineaMongoContext.Colecciones.Itinerarios).Find(FilterDefinition<Itinerario>.Empty).SortByDescending(i => i.idSql).Limit(100).ToListAsync();
                    ViewBag.Tramos = ((List<Itinerario>)ViewBag.Itinerarios).ToDictionary(i => i._id, i => i.tramos.Count);
                    return View(new List<Vuelo>());
                }
                if (tab == "frecuencias") return View(new List<Vuelo>());

                if (h < d || (h - d).TotalDays > 366)
                {
                    TempData["Error"] = "El rango de fechas no es válido (máximo 366 días y 'hasta' no puede ser anterior a 'desde').";
                    return View(new List<Vuelo>());
                }

                var filtro = Builders<Vuelo>.Filter.Gte(v => v.fecha, Utc(d)) & Builders<Vuelo>.Filter.Lte(v => v.fecha, Utc(h));
                if (!string.IsNullOrEmpty(rutaId)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.ruta.rutaId, rutaId);
                if (!string.IsNullOrEmpty(estado)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.estado, estado);

                var lista = await ColVuelos.Find(filtro).SortBy(v => v.fecha).ThenBy(v => v.idSql).Limit(500).ToListAsync();
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar los vuelos.");
                TempData["Error"] = "No se pudieron cargar los vuelos. Verifique la conexión con MongoDB.";
                return View(new List<Vuelo>());
            }
        }

        // POST: genera los vuelos que faltan para las frecuencias activas dentro del rango y asigna aeronave libre si existe
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Generar(DateTime desde, DateTime hasta)
        {
            try
            {
                desde = desde.Date; hasta = hasta.Date;
                if (hasta < desde || (hasta - desde).TotalDays > 366)
                {
                    TempData["Error"] = "El rango de fechas no es válido (máximo 366 días).";
                    return RedirectToAction(nameof(Index), new { desde, hasta });
                }
                if (desde < DateTime.Today)
                {
                    TempData["Error"] = "No se pueden generar vuelos en fechas pasadas.";
                    return RedirectToAction(nameof(Index), new { desde, hasta });
                }

                var rutas = (await _vuelos.RutasAsync()).Values.Where(r => r.activa).ToList();
                var aeronaves = (await _vuelos.AeronavesAsync()).Values.Where(a => a.estado == "DISPONIBLE").OrderBy(a => a.matricula).ToList();

                // Vuelos existentes del rango (para no duplicar y para detectar traslapes de aeronave)
                var desdeUtc = Utc(desde); var hastaUtc = Utc(hasta);
                var existentes = await ColVuelos.Find(v => v.fecha >= desdeUtc && v.fecha <= hastaUtc).ToListAsync();
                var todasFrec = (await _vuelos.RutasAsync()).Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
                int creados = 0;

                for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
                {
                    int dow = ((int)dia.DayOfWeek + 6) % 7 + 1;      // 1 = lunes ... 7 = domingo
                    foreach (var ruta in rutas)
                    {
                        foreach (var f in ruta.frecuencias.Where(x => x.activa && x.diaSemana == dow))
                        {
                            if (existentes.Any(v => v.frecuenciaId == f.idSql && v.fecha.Date == dia)) continue;

                            // Primera aeronave disponible sin traslape ese día (RNP-02)
                            var (ini, fin) = Rango(f);
                            Aeronave? elegida = null;
                            foreach (var a in aeronaves)
                            {
                                bool choca = existentes.Any(v => v.aeronaveId == a._id && v.fecha.Date == dia && v.estado != "CANCELADO" &&
                                    Traslapa(ini, fin, Rango(todasFrec[v.frecuenciaId])));
                                if (!choca) { elegida = a; break; }
                            }

                            var nuevo = await _servicio.InsertarAsync(AerolineaMongoContext.Colecciones.Vuelos, idSql => new Vuelo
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

                TempData["Exito"] = creados == 0 ? "No faltaban vuelos en el rango: ya estaban generados." : "Se generaron " + creados + " vuelos.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar vuelos.");
                TempData["Error"] = "No se pudieron generar los vuelos. Intente nuevamente.";
            }
            return RedirectToAction(nameof(Index), new { desde, hasta });
        }

        // La aeronave se copia dentro del vuelo (esquema embebido de la base)
        private static VueloAeronave? Embeber(Aeronave? a) => a == null ? null : new VueloAeronave
        {
            aeronaveId = a._id, matricula = a.matricula, modelo = a.modelo.nombre, fabricante = a.modelo.fabricante, capacidadAsientos = a.modelo.capacidadAsientos
        };

        private static bool Traslapa(int ini1, int fin1, (int Inicio, int Fin) b) => ini1 < b.Fin && b.Inicio < fin1;

        // GET: /VuelosAdmin/Conflictos?desde=&hasta=  → superposiciones de aeronave
        public async Task<IActionResult> Conflictos(DateTime? desde, DateTime? hasta)
        {
            var d = (desde ?? DateTime.Today).Date;
            var h = (hasta ?? d.AddDays(30)).Date;
            ViewBag.Desde = d; ViewBag.Hasta = h;
            var conflictos = new List<(Vuelo A, Vuelo B)>();

            try
            {
                var rutas = await _vuelos.RutasAsync();
                var frec = rutas.Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
                var dUtc = Utc(d); var hUtc = Utc(h);
                var vuelos = await ColVuelos.Find(v => v.fecha >= dUtc && v.fecha <= hUtc && v.aeronave != null && v.estado != "CANCELADO").ToListAsync();

                foreach (var grupo in vuelos.GroupBy(v => new { v.aeronaveId, v.fecha }))
                {
                    var lista = grupo.ToList();
                    for (int i = 0; i < lista.Count; i++)
                        for (int j = i + 1; j < lista.Count; j++)
                        {
                            var r1 = Rango(frec[lista[i].frecuenciaId]);
                            if (Traslapa(r1.Inicio, r1.Fin, Rango(frec[lista[j].frecuenciaId]))) conflictos.Add((lista[i], lista[j]));
                        }
                }
                ViewBag.Rutas = rutas;
                ViewBag.Aeronaves = await _vuelos.AeronavesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar conflictos de aeronave.");
                TempData["Error"] = "No se pudieron consultar los conflictos. Intente nuevamente.";
                ViewBag.Rutas = new Dictionary<string, Ruta>();
                ViewBag.Aeronaves = new Dictionary<string, Aeronave>();
            }
            return View(conflictos);
        }

        // GET: /VuelosAdmin/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var vuelo = await BuscarAsync(id);
            if (vuelo == null) return NoEncontrado();
            await CargarEdicionAsync(vuelo);
            return View(vuelo);
        }

        // POST: cambia aeronave o estado respetando RNP-01/02 y las reglas de estado
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string? aeronaveId, string estado)
        {
            try
            {
                var vuelo = await BuscarAsync(id);
                if (vuelo == null) return NoEncontrado();

                if (vuelo.estado == "COMPLETADO")
                {
                    TempData["Error"] = "No se pueden modificar vuelos COMPLETADOS.";
                    return RedirectToAction(nameof(Index));
                }

                aeronaveId = string.IsNullOrEmpty(aeronaveId) ? null : aeronaveId;
                string? error = null;
                var estados = new[] { "PROGRAMADO", "CONFIRMADO", "CANCELADO", "COMPLETADO" };
                var rutas = await _vuelos.RutasAsync();
                var frecuencia = rutas[vuelo.rutaId].frecuencias.First(f => f.idSql == vuelo.frecuenciaId);

                if (!estados.Contains(estado)) error = "Seleccione un estado válido.";

                if (error == null && aeronaveId != null)
                {
                    var nave = await _vuelos.AeronaveAsync(aeronaveId);
                    if (nave == null) error = "La aeronave seleccionada no existe.";
                    else if (nave.estado != "DISPONIBLE" && aeronaveId != vuelo.aeronaveId) error = "La aeronave " + nave.matricula + " no está disponible y no recibe nuevas asignaciones.";
                    else if (estado != "CANCELADO")
                    {
                        // RNP-02: sin superposición horaria de la misma aeronave
                        var mismos = await ColVuelos.Find(v => v.aeronave!.aeronaveId == aeronaveId && v.fecha == vuelo.fecha && v._id != id && v.estado != "CANCELADO").ToListAsync();
                        var frecuencias = rutas.Values.SelectMany(r => r.frecuencias).ToDictionary(f => f.idSql);
                        var propio = Rango(frecuencia);
                        foreach (var otro in mismos)
                        {
                            var fo = frecuencias[otro.frecuenciaId];
                            if (Traslapa(propio.Inicio, propio.Fin, Rango(fo)))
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
                    vuelo.aeronave = aeronaveId == null ? null : Embeber(await _vuelos.AeronaveAsync(aeronaveId)); vuelo.estado = estado;
                    ModelState.AddModelError(string.Empty, error);
                    await CargarEdicionAsync(vuelo);
                    return View(vuelo);
                }

                await ColVuelos.UpdateOneAsync(v => v._id == id, Builders<Vuelo>.Update.Set(v => v.aeronave, Embeber(aeronaveId == null ? null : await _vuelos.AeronaveAsync(aeronaveId))).Set(v => v.estado, estado));
                TempData["Exito"] = "Cambios guardados.";
                return RedirectToAction(nameof(Index), new { desde = vuelo.fecha.Date, hasta = vuelo.fecha.Date.AddDays(14) });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar el vuelo {Id}.", id);
                TempData["Error"] = "No se pudo guardar. Intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }

        // ---- Apoyo ----

        private async Task CargarEdicionAsync(Vuelo vuelo)
        {
            var rutas = await _vuelos.RutasAsync();
            var aeropuertos = await _vuelos.AeropuertosAsync();
            var ruta = rutas[vuelo.rutaId];
            ViewBag.Ruta = ruta;
            ViewBag.Origen = aeropuertos[ruta.aeropuertoOrigenId];
            ViewBag.Destino = aeropuertos[ruta.aeropuertoDestinoId];
            ViewBag.Frecuencia = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId);
            ViewBag.Aeronaves = (await _vuelos.AeronavesAsync()).Values.OrderBy(a => a.matricula).ToList();
        }

        private async Task<Vuelo?> BuscarAsync(string? id)
        {
            if (string.IsNullOrEmpty(id) || !ObjectId.TryParse(id, out _)) return null;
            try { return await ColVuelos.Find(v => v._id == id).FirstOrDefaultAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Error al buscar el vuelo {Id}.", id); return null; }
        }

        private IActionResult NoEncontrado()
        {
            TempData["Error"] = "El vuelo no existe.";
            return RedirectToAction(nameof(Index));
        }
    }
}
