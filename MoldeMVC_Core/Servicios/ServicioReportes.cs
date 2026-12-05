using MongoDB.Driver;
using MongoDB.Driver.Linq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Consultas y reportes administrativos (RF-045, RF-046): ocupación de vuelos, reservas y pagos.
    // El resultado es una tabla de texto (columnas + filas) que la vista dibuja tal cual.
    public class ServicioReportes
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ServicioReservas _reservas;
        private readonly IReloj _reloj;

        public ServicioReportes(AerolineaMongoContext context, ServicioVuelos vuelos, ServicioReservas reservas, IReloj reloj)
        {
            _context = context;
            _vuelos = vuelos;
            _reservas = reservas;
            _reloj = reloj;
        }

        public static bool RangoValido(DateTime desde, DateTime hasta) => hasta >= desde && (hasta - desde).TotalDays <= 366;

        // Indicadores del panel de accesos: (vuelos de hoy, reservas pendientes, vuelos de hoy sin aeronave)
        public async Task<(long VuelosHoy, long ReservasPendientes, long SinAeronave)> IndicadoresAsync()
        {
            await _reservas.ExpirarVencidasAsync();
            var hoy = DateTime.SpecifyKind(_reloj.Ahora.Date, DateTimeKind.Utc);
            var manana = hoy.AddDays(1);
            var vuelos = _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos);

            var vuelosHoy = await vuelos.CountDocumentsAsync(v => v.fecha >= hoy && v.fecha < manana);
            var pendientes = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).CountDocumentsAsync(r => r.estado == "PENDIENTE");
            var sinAeronave = await vuelos.CountDocumentsAsync(v => v.fecha >= hoy && v.aeronave == null && v.estado != "CANCELADO");
            return (vuelosHoy, pendientes, sinAeronave);
        }

        public async Task<(string[] Columnas, List<string[]> Filas)> EjecutarAsync(string consulta, DateTime desde, DateTime hasta, string? rutaId, string? aeronaveId, string? estado)
        {
            var rutas = await _vuelos.RutasAsync();
            var aeropuertos = await _vuelos.AeropuertosAsync();
            var aeronaves = await _vuelos.AeronavesAsync();
            var dUtc = DateTime.SpecifyKind(desde, DateTimeKind.Utc);
            var hUtc = DateTime.SpecifyKind(hasta, DateTimeKind.Utc);
            var filas = new List<string[]>();
            string TextoRuta(string rId) { var r = rutas[rId]; return aeropuertos[r.aeropuertoOrigenId].codigoIATA + " → " + aeropuertos[r.aeropuertoDestinoId].codigoIATA; }

            if (consulta == "ocupacion")
            {
                var filtro = Builders<Vuelo>.Filter.Gte(v => v.fecha, dUtc) & Builders<Vuelo>.Filter.Lte(v => v.fecha, hUtc);
                if (!string.IsNullOrEmpty(rutaId)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.ruta.rutaId, rutaId);
                if (!string.IsNullOrEmpty(aeronaveId)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, aeronaveId);
                if (!string.IsNullOrEmpty(estado)) filtro &= Builders<Vuelo>.Filter.Eq(v => v.estado, estado);

                var vuelos = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(filtro).SortBy(v => v.fecha).ThenBy(v => v.idSql).Limit(1000).ToListAsync();
                var ocupados = await _vuelos.OcupadosPorVueloAsync(vuelos.Select(v => v._id));
                foreach (var v in vuelos)
                {
                    var nave = v.aeronaveId != null && aeronaves.ContainsKey(v.aeronaveId) ? aeronaves[v.aeronaveId] : null;
                    int cap = nave?.modelo.capacidadAsientos ?? 0;
                    int oc = ocupados.GetValueOrDefault(v._id);
                    filas.Add(new[] { v.Codigo, v.fecha.ToString("dd/MM/yyyy"), TextoRuta(v.rutaId), nave?.matricula ?? "Sin asignar", cap.ToString(), oc.ToString(), Math.Max(cap - oc, 0).ToString(), v.estado });
                }
                return (new[] { "Vuelo", "Fecha", "Ruta", "Aeronave", "Capacidad", "Ocupados", "Disponibles", "Estado" }, filas);
            }

            if (consulta == "reservas")
            {
                var filtro = Builders<Reserva>.Filter.Gte(r => r.fechaCreacion, dUtc) & Builders<Reserva>.Filter.Lt(r => r.fechaCreacion, hUtc.AddDays(1));
                if (!string.IsNullOrEmpty(estado)) filtro &= Builders<Reserva>.Filter.Eq(r => r.estado, estado);
                var lista = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(filtro).SortByDescending(r => r.fechaCreacion).Limit(1000).ToListAsync();
                var ctx = await _reservas.ContextoAsync(lista);
                var asig = (Dictionary<string, List<Asignacion>>)ctx["Asignaciones"];
                var compras = (Dictionary<string, Compra>)ctx["Compras"];
                foreach (var r in lista)
                    filas.Add(new[] { r.codigoReserva, r.fechaCreacion.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                        r.fechaExpiracion == null ? "—" : r.fechaExpiracion.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                        asig.GetValueOrDefault(r._id)?.Count.ToString() ?? "0", compras.ContainsKey(r._id) ? compras[r._id].importe.ToString("N2") : "—", r.estado });
                return (new[] { "Reserva", "Creada", "Vence", "Pasajeros", "Total (USD)", "Estado" }, filas);
            }

            var filtroCompras = Builders<Compra>.Filter.Gte(c => c.fechaCompra, dUtc) & Builders<Compra>.Filter.Lt(c => c.fechaCompra, hUtc.AddDays(1));
            if (!string.IsNullOrEmpty(estado)) filtroCompras &= Builders<Compra>.Filter.Eq(c => c.estado, estado);
            var listaCompras = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras).Find(filtroCompras).SortByDescending(c => c.fechaCompra).Limit(1000).ToListAsync();
            var rIds = listaCompras.Select(c => c.reservaId).ToList();
            var reservas = (await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => rIds.Contains(r._id)).ToListAsync()).ToDictionary(r => r._id);
            foreach (var c in listaCompras)
            {
                var p = c.pagos.OrderBy(x => x.idSql).LastOrDefault();
                filas.Add(new[] { reservas.ContainsKey(c.reservaId) ? reservas[c.reservaId].codigoReserva : "—", c.fechaCompra.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                    c.importe.ToString("N2"), c.estado, p?.estado ?? "—", p == null ? "—" : p.marcaTarjeta + " ···· " + p.ultimosCuatroDigitos, p?.codigoOperacion ?? "—" });
            }
            return (new[] { "Reserva", "Fecha", "Importe (USD)", "Compra", "Último pago", "Tarjeta", "Operación" }, filas);
        }

        // MOD-12: indicadores del dashboard administrativo (datos que la vista lee como ViewBag)
        public async Task<Dictionary<string, object>> DashboardAsync()
        {
            var datos = new Dictionary<string, object>();
        await _reservas.ExpirarVencidasAsync();
        var rutas = await _vuelos.RutasAsync();
        var aeropuertos = await _vuelos.AeropuertosAsync();
        var aeronaves = await _vuelos.AeronavesAsync();
        string TextoRuta(string rId) { var r = rutas[rId]; return aeropuertos[r.aeropuertoOrigenId].codigoIATA + " → " + aeropuertos[r.aeropuertoDestinoId].codigoIATA; }

        // Reservas por estado y reservas creadas en los últimos 7 días
        var reservas = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(FilterDefinition<Reserva>.Empty).ToListAsync();
        datos["ReservasPorEstado"] = reservas.GroupBy(r => r.estado).ToDictionary(g => g.Key, g => (long)g.Count());
        var hoy = _reloj.Ahora.Date;
        datos["ReservasPorDia"] = Enumerable.Range(0, 7).Select(i => hoy.AddDays(-6 + i))
            .Select(dia => new KeyValuePair<string, int>(dia.ToString("dd/MM"), reservas.Count(r => r.fechaCreacion.ToLocalTime().Date == dia))).ToList();

        // Ventas: compras pagadas
        var compras = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras).Find(c => c.estado == "PAGADA").ToListAsync();
        datos["VentasTotal"] = compras.Sum(c => c.importe);
        datos["Pagadas"] = compras.Count;

        // Ingresos por ruta (asignaciones confirmadas)
        var asignaciones = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones).Find(a => a.estado == "CONFIRMADA").ToListAsync();
        datos["Pasajeros"] = (long)asignaciones.Count;
        var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
        var vuelosConf = vueloIds.Count == 0 ? new List<Vuelo>() : await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => vueloIds.Contains(v._id)).ToListAsync();
        var rutaDeVuelo = vuelosConf.ToDictionary(v => v._id, v => v.rutaId);
        datos["IngresosPorRuta"] = asignaciones.GroupBy(a => TextoRuta(rutaDeVuelo[a.vueloId]))
            .Select(g => new KeyValuePair<string, decimal>(g.Key, g.Sum(a => a.importeTramo))).OrderByDescending(k => k.Value).ToList();

        // Pagos simulados
        // (los pagos están embebidos en las compras: LINQ sobre el arreglo)
        var estadosPagos = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras).AsQueryable()
            .SelectMany(c => c.pagos).Select(p => p.estado).ToListAsync();
        datos["PagosAprobados"] = (long)estadosPagos.Count(e => e == "APROBADO");
        datos["PagosRechazados"] = (long)estadosPagos.Count(e => e == "RECHAZADO");

        // Ocupación de los próximos vuelos
        var hoyUtc = DateTime.SpecifyKind(hoy, DateTimeKind.Utc);
        var proximos = await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos)
            .Find(v => v.fecha >= hoyUtc && v.aeronave != null && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"))
            .SortBy(v => v.fecha).Limit(10).ToListAsync();
        datos["VuelosProximos"] = proximos.Count;
        var ocupados = await _vuelos.OcupadosPorVueloAsync(proximos.Select(v => v._id));
        datos["OcupacionProxima"] = proximos.Select(v =>
        {
            int cap = aeronaves[v.aeronaveId!].modelo.capacidadAsientos;
            int pct = cap == 0 ? 0 : (int)Math.Round(100.0 * ocupados.GetValueOrDefault(v._id) / cap);
            return new KeyValuePair<string, int>(v.Codigo + " · " + v.fecha.ToString("dd/MM") + " · " + TextoRuta(v.rutaId), pct);
        }).ToList();
            return datos;
        }
    }
}
