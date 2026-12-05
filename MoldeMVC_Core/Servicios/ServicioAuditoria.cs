using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MongoDB.Bson;

namespace MoldeMVC_Core.Servicios
{
    // RF-049: registra las operaciones críticas (quién, cuándo, qué y resultado).
    // Un fallo al auditar NUNCA debe romper la operación del usuario: se registra en el log y se continúa.
    public class ServicioAuditoria
    {
        public const string Exito = "EXITO";
        public const string Rechazado = "RECHAZADO";
        public const string Error = "ERROR";

        private readonly AerolineaMongoContext _context;
        private readonly IReloj _reloj;
        private readonly ILogger<ServicioAuditoria> _logger;

        public ServicioAuditoria(AerolineaMongoContext context, IReloj reloj, ILogger<ServicioAuditoria> logger)
        {
            _context = context;
            _reloj = reloj;
            _logger = logger;
        }

        public async Task RegistrarAsync(string? usuarioId, string operacion, string tipoEntidad, string? entidadId, string resultado, string? detalle = null)
        {
            try
            {
                var col = _context.Coleccion<Auditoria>(AerolineaMongoContext.Colecciones.Auditoria);
                var ultimo = await col.Find(FilterDefinition<Auditoria>.Empty).SortByDescending(a => a.idSql).Limit(1).FirstOrDefaultAsync();

                await col.InsertOneAsync(new Auditoria
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = (ultimo == null ? 0 : ultimo.idSql) + 1,
                    fecha = _reloj.AhoraUtc,
                    usuarioId = usuarioId ?? "",
                    operacion = operacion,
                    tipoEntidad = tipoEntidad,
                    entidadId = entidadId,
                    resultado = resultado,
                    detalle = detalle
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar la auditoría de {Operacion}.", operacion);
            }
        }

        // Últimos eventos para consultarlos (pantalla de historial)
        public async Task<List<Auditoria>> UltimosAsync(string? entidadId, int cantidad = 50)
        {
            var col = _context.Coleccion<Auditoria>(AerolineaMongoContext.Colecciones.Auditoria);
            var filtro = string.IsNullOrEmpty(entidadId) ? FilterDefinition<Auditoria>.Empty : Builders<Auditoria>.Filter.Eq(a => a.entidadId, entidadId);
            return await col.Find(filtro).SortByDescending(a => a.fecha).Limit(cantidad).ToListAsync();
        }
    }
}
