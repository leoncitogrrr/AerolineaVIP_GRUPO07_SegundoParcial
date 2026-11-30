using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Servicios;
using System.Security.Claims;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 16: comprobantes académicos (no tributarios) y descarga en PDF
    [Authorize(Roles = RolesSistema.Pasajero + "," + RolesSistema.Personal)]
    public class ComprobantesController : Controller
    {
        private readonly ILogger<ComprobantesController> _logger;
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly UserManager<IdentityUser> _userManager;

        public ComprobantesController(ILogger<ComprobantesController> logger, AerolineaMongoContext context,
                                      ServicioVuelos vuelos, UserManager<IdentityUser> userManager)
        {
            _logger = logger;
            _context = context;
            _vuelos = vuelos;
            _userManager = userManager;
        }

        private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private bool EsPersonal => User.IsInRole(RolesSistema.Counter) || User.IsInRole(RolesSistema.Administrador) || User.IsInRole(RolesSistema.Superusuario);

        // GET: /Comprobantes?tipo=FACTURA
        public async Task<IActionResult> Index(string? tipo)
        {
            try
            {
                var reservasCol = _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
                var comprasCol = _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras);

                // Los comprobantes están embebidos en la compra: se leen las compras y se aplanan sus arreglos
                var filtro = Builders<Compra>.Filter.Empty;
                if (!EsPersonal)
                {
                    var reservaIds = await reservasCol.Find(r => r.usuarioId == UsuarioId).Project(r => r._id).ToListAsync();
                    filtro = Builders<Compra>.Filter.In(c => c.reservaId, reservaIds);
                }
                var compras = await comprasCol.Find(filtro).ToListAsync();

                var pares = compras.SelectMany(c => c.comprobantes.Select(x => new { Compra = c, Comp = x }))
                    .Where(x => string.IsNullOrEmpty(tipo) || x.Comp.tipo == tipo)
                    .OrderByDescending(x => x.Comp.fechaEmision)
                    .Take(200)
                    .ToList();
                var lista = pares.Select(x => x.Comp).ToList();

                var reservaIdsLista = pares.Select(x => x.Compra.reservaId).Distinct().ToList();
                var reservas = await reservasCol.Find(r => reservaIdsLista.Contains(r._id)).ToListAsync();
                ViewBag.CompraDe = pares.ToDictionary(x => x.Comp.idSql, x => x.Compra);
                ViewBag.Reservas = reservas.ToDictionary(r => r._id);
                ViewBag.Tipo = tipo ?? "";
                return View(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar los comprobantes.");
                TempData["Error"] = "No se pudieron cargar los comprobantes. Intente nuevamente.";
                ViewBag.CompraDe = new Dictionary<int, Compra>();
                ViewBag.Reservas = new Dictionary<string, Reserva>();
                ViewBag.Tipo = "";
                return View(new List<Comprobante>());
            }
        }

        // GET: /Comprobantes/Pdf/{id}  → se abre en el navegador (también se puede descargar)
        public async Task<IActionResult> Pdf(int id)
        {
            int idComprobante = id;
            try
            {
                if (id <= 0) return NotFound();

                // El id es el idSql del comprobante (embebido en una compra)
                var compra = await _context.Coleccion<Compra>(AerolineaMongoContext.Colecciones.Compras)
                    .Find(c => c.comprobantes.Any(x => x.idSql == idComprobante)).FirstOrDefaultAsync();
                if (compra == null) return NotFound();
                var comp = compra.comprobantes.First(x => x.idSql == idComprobante);
                var reserva = await _context.Coleccion<Reserva>(AerolineaMongoContext.Colecciones.Reservas).Find(r => r._id == compra.reservaId).FirstAsync();
                if (reserva.usuarioId != UsuarioId && !EsPersonal) return Forbid();

                var asignaciones = await _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                    .Find(a => a.reservaId == reserva._id).SortBy(a => a.idSql).ToListAsync();
                var pasIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
                var pasajeros = (await _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros).Find(p => pasIds.Contains(p._id!)).ToListAsync()).ToDictionary(p => p._id!);
                var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
                var vuelos = (await _context.Coleccion<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => vueloIds.Contains(v._id)).ToListAsync()).ToDictionary(v => v._id);
                var aeronaves = await _vuelos.AeronavesAsync();

                var lineas = new List<(string Pasajero, string Vuelo, string Ruta, string FechaHora, string Asiento, decimal Importe)>();
                foreach (var a in asignaciones)
                {
                    var v = vuelos[a.vueloId];
                    var f = v.frecuencia;
                    var nave = v.aeronaveId != null && aeronaves.ContainsKey(v.aeronaveId) ? aeronaves[v.aeronaveId] : null;
                    var asiento = nave?.asientos.FirstOrDefault(s => s.numeroAsiento == a.numeroAsiento)?.codigo ?? a.numeroAsiento.ToString();
                    var p = pasajeros[a.pasajeroId];
                    lineas.Add((p.nombres + " " + p.apellidos, v.Codigo,
                        v.ruta.origen.localidad + " - " + v.ruta.destino.localidad,
                        v.fecha.ToString("dd/MM/yyyy") + " " + f.horaSalida.Substring(0, 5),
                        asiento + (a.estado == "CONFIRMADA" ? "" : " (" + a.estado.ToLower() + ")"), a.importeTramo));
                }

                // Pago más reciente de la compra (aprobado o reversado)
                var pago = compra.pagos.Where(p => p.estado == "APROBADO" || p.estado == "REVERSADO").OrderByDescending(p => p.idSql).FirstOrDefault();

                // Datos del emisor: colección propia "datosEmisor" (un solo documento)
                var emisor = await _context.Coleccion<DatosEmisor>(AerolineaMongoContext.Colecciones.DatosEmisor)
                    .Find(FilterDefinition<DatosEmisor>.Empty).FirstOrDefaultAsync();

                var usuario = await _userManager.FindByIdAsync(reserva.usuarioId);
                string tipoTexto = comp.tipo switch
                {
                    "CONFIRMACION" => "CONFIRMACION DE RESERVA",
                    "FACTURA" => "COMPROBANTE ACADEMICO (NO TRIBUTARIO)",
                    _ => "NOTA DE CREDITO ACADEMICA"
                };

                var bytes = GeneradorPdf.Comprobante(tipoTexto, comp.numero, comp.estado, comp.fechaEmision.ToLocalTime(), reserva.codigoReserva,
                    usuario?.UserName ?? "-", compra.estado,
                    pago == null ? "-" : pago.marcaTarjeta + " ···· " + pago.ultimosCuatroDigitos, pago?.codigoOperacion ?? "-",
                    lineas, compra.importe, comp.tipo == "NOTA_CREDITO" ? (comp.importe ?? 0) : 0,
                    emisor?.nombreComercial ?? "Aerolínea VIP", emisor?.identificacion ?? "PENDIENTE", emisor?.direccion ?? "PENDIENTE",
                    emisor?.leyendaComprobante ?? "Comprobante académico de una operación simulada.");

                return File(bytes, "application/pdf");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar el PDF del comprobante {ComprobanteId}.", id);
                TempData["Error"] = "No se pudo generar el PDF. Intente nuevamente.";
                return RedirectToAction("Index");
            }
        }
    }
}
