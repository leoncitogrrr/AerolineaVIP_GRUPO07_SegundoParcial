using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Un asiento fue tomado por otra persona mientras se confirmaba (índice único de Mongo)
    public class AsientoNoDisponibleException : Exception
    {
        public AsientoNoDisponibleException(string mensaje) : base(mensaje) { }
    }

    public class ResultadoPago
    {
        public bool Aprobado { get; set; }
        public string Mensaje { get; set; } = "";
    }

    public class ResultadoCancelacion
    {
        public int PorcentajeReembolso { get; set; }
        public decimal Reembolso { get; set; }
    }

    // Lógica de reservas, compras, pagos simulados, cancelaciones, check-in y comprobantes.
    // MongoDB (sin transacciones en servidor único): los pasos van en orden y, si algo falla, se compensa.
    public class ServicioReservas
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly ILogger<ServicioReservas> _logger;

        public ServicioReservas(AerolineaMongoContext context, ServicioVuelos vuelos, ILogger<ServicioReservas> logger)
        {
            _context = context;
            _vuelos = vuelos;
            _logger = logger;
        }

        private IMongoCollection<T> Col<T>(string nombre) => _context.Coleccion<T>(nombre);

        // ---------- Utilidades ----------

        private static bool EsDuplicado(Exception ex)
        {
            if (ex is MongoWriteException mw) return mw.WriteError?.Category == ServerErrorCategory.DuplicateKey;
            return false;
        }

        private static bool DuplicadoDeIdSql(Exception ex) => EsDuplicado(ex) && ex.Message.Contains("idSql");

        // idSql siguiente = máximo + 1 (el SQL original usaba IDENTITY)
        private async Task<int> SiguienteIdSqlAsync(string coleccion)
        {
            var doc = await _context.Database.GetCollection<BsonDocument>(coleccion)
                .Find(FilterDefinition<BsonDocument>.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("idSql"))
                .Limit(1)
                .FirstOrDefaultAsync();
            return doc == null ? 1 : doc["idSql"].ToInt32() + 1;
        }

        // Inserta calculando idSql; si dos usuarios calculan el mismo número, reintenta con el siguiente
        public async Task<T> InsertarAsync<T>(string coleccion, Func<int, T> crear)
        {
            for (int intento = 0; ; intento++)
            {
                var item = crear(await SiguienteIdSqlAsync(coleccion));
                try
                {
                    await Col<T>(coleccion).InsertOneAsync(item);
                    return item;
                }
                catch (MongoWriteException ex) when (DuplicadoDeIdSql(ex) && intento < 5)
                {
                    _logger.LogWarning("idSql repetido en {Coleccion}; se reintenta.", coleccion);
                }
            }
        }

        private static string NuevoId() => ObjectId.GenerateNewId().ToString();

        // ---------- Crear la reserva (pantalla 10) ----------

        public async Task<(Reserva Reserva, Compra Compra)> CrearReservaAsync(
            string usuarioId, Vuelo vuelo, Aeronave aeronave, Ruta ruta, FrecuenciaRuta frecuencia,
            List<int> asientos, List<Pasajero> pasajeros, string clave)
        {
            var colReservas = Col<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
            var colCompras = Col<Compra>(AerolineaMongoContext.Colecciones.Compras);
            var colAsig = Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones);
            var colPas = Col<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros);

            // Idempotencia: si ya se creó con esta clave (doble clic / recarga) se devuelve lo mismo
            var compraPrevia = await colCompras.Find(c => c.claveIdempotencia == clave).FirstOrDefaultAsync();
            if (compraPrevia != null)
            {
                var reservaPrevia = await colReservas.Find(r => r._id == compraPrevia.reservaId).FirstAsync();
                return (reservaPrevia, compraPrevia);
            }

            var ahora = DateTime.UtcNow;
            var salidaUtc = DateTime.SpecifyKind(PoliticasAerolinea.Salida(vuelo, frecuencia), DateTimeKind.Local).ToUniversalTime();
            var vence = ahora.AddHours(PoliticasAerolinea.HorasRetencionReserva);
            if (vence > salidaUtc) vence = salidaUtc;      // nunca más allá de la salida

            // 1) Reserva PENDIENTE
            var reserva = await InsertarAsync(AerolineaMongoContext.Colecciones.Reservas, id => new Reserva
            {
                _id = NuevoId(),
                idSql = id,
                codigoReserva = "RV" + id.ToString("D8"),
                usuarioId = usuarioId,
                fechaCreacion = ahora,
                fechaExpiracion = vence,
                estado = "PENDIENTE"
            });

            try
            {
                // 2) Pasajeros (se reutiliza el que ya exista con el mismo documento) y 3) asignaciones de asiento
                for (int i = 0; i < pasajeros.Count; i++)
                {
                    var p = pasajeros[i];
                    var codigoDoc = p.tipoDocumentoCodigo;
                    var existente = await colPas.Find(x => x.tipoDocumento!.codigo == codigoDoc && x.numeroDocumento == p.numeroDocumento).FirstOrDefaultAsync();
                    string pasajeroId;
                    if (existente != null)
                    {
                        pasajeroId = existente._id!;
                    }
                    else
                    {
                        try
                        {
                            var nuevo = await InsertarAsync(AerolineaMongoContext.Colecciones.Pasajeros, id => new Pasajero
                            {
                                _id = NuevoId(),
                                idSql = id,
                                tipoDocumento = new TipoDocumentoEmb { codigo = codigoDoc, descripcion = codigoDoc == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad" },
                                numeroDocumento = p.numeroDocumento,
                                nombres = p.nombres,
                                apellidos = p.apellidos,
                                fechaNacimiento = p.fechaNacimiento == null ? null : DateTime.SpecifyKind(p.fechaNacimiento.Value.Date, DateTimeKind.Utc),
                                correo = string.IsNullOrWhiteSpace(p.correo) ? null : p.correo,
                                telefono = string.IsNullOrWhiteSpace(p.telefono) ? null : p.telefono,
                                fechaRegistro = ahora
                            });
                            pasajeroId = nuevo._id!;
                        }
                        catch (MongoWriteException ex) when (EsDuplicado(ex))
                        {
                            // Otro usuario lo registró justo antes: se reutiliza
                            var otro = await colPas.Find(x => x.tipoDocumento!.codigo == codigoDoc && x.numeroDocumento == p.numeroDocumento).FirstAsync();
                            pasajeroId = otro._id!;
                        }
                    }

                    var codigoAsiento = aeronave.asientos.First(a => a.numeroAsiento == asientos[i]).codigo;
                    var numAsiento = asientos[i];

                    // Primera barrera: el asiento ya está tomado por otra reserva
                    var ocupado = await colAsig.Find(a => a.vueloId == vuelo._id && a.numeroAsiento == numAsiento
                        && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA")).AnyAsync();
                    if (ocupado) throw new AsientoNoDisponibleException("El asiento " + codigoAsiento + " ya no está disponible. Seleccione otro.");

                    var asignacion = await InsertarAsync(AerolineaMongoContext.Colecciones.Asignaciones, id => new Asignacion
                    {
                        _id = NuevoId(),
                        idSql = id,
                        reservaId = reserva._id,
                        pasajeroId = pasajeroId,
                        vueloId = vuelo._id,
                        numeroAsiento = numAsiento,
                        importeTramo = ruta.tarifaReferencial,
                        estado = "PENDIENTE",
                        fechaAsignacion = ahora,
                        checkIn = null
                    });

                    // Segunda barrera (la base no tiene índice único de asiento): si dos personas insertaron a la vez,
                    // gana la asignación con el _id menor y la otra se deshace.
                    var miId = asignacion._id;
                    var rival = await colAsig.Find(a => a.vueloId == vuelo._id && a.numeroAsiento == numAsiento && a._id != miId
                        && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA")).ToListAsync();
                    if (rival.Any(r => string.CompareOrdinal(r._id, miId) < 0))
                        throw new AsientoNoDisponibleException("El asiento " + codigoAsiento + " ya no está disponible. Seleccione otro.");
                }

                // 4) Compra PENDIENTE
                var total = ruta.tarifaReferencial * pasajeros.Count;
                var compra = await InsertarAsync(AerolineaMongoContext.Colecciones.Compras, id => new Compra
                {
                    _id = NuevoId(),
                    idSql = id,
                    reservaId = reserva._id,
                    fechaCompra = ahora,
                    importe = total,
                    moneda = "USD",
                    estado = "PENDIENTE",
                    claveIdempotencia = clave
                });
                return (reserva, compra);
            }
            catch
            {
                // Compensación: se deshace lo creado para no dejar asientos retenidos
                await colAsig.DeleteManyAsync(a => a.reservaId == reserva._id);
                await colReservas.DeleteOneAsync(r => r._id == reserva._id);
                throw;
            }
        }

        // ---------- Expirar reservas vencidas ----------

        public async Task<long> ExpirarVencidasAsync()
        {
            var ahora = DateTime.UtcNow;
            var colReservas = Col<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
            var vencidas = await colReservas.Find(r => r.estado == "PENDIENTE" && r.fechaExpiracion != null && r.fechaExpiracion < ahora).ToListAsync();
            foreach (var r in vencidas)
            {
                // El filtro por estado evita pisar una reserva que se pagó justo ahora
                var res = await colReservas.UpdateOneAsync(x => x._id == r._id && x.estado == "PENDIENTE",
                    Builders<Reserva>.Update.Set(x => x.estado, "EXPIRADA"));
                if (res.ModifiedCount == 0) continue;

                await Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                    .UpdateManyAsync(a => a.reservaId == r._id && a.estado == "PENDIENTE",
                        Builders<Asignacion>.Update.Set(a => a.estado, "LIBERADA"));
                await Col<Compra>(AerolineaMongoContext.Colecciones.Compras)
                    .UpdateManyAsync(c => c.reservaId == r._id && c.estado == "PENDIENTE",
                        Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));
            }
            return vencidas.Count;
        }

        // ---------- Pago simulado (pantalla 11) ----------
        // Los pagos y comprobantes van EMBEBIDOS en la compra: se agregan con $push y el cambio de estado es atómico.

        // Siguiente idSql de un elemento embebido (los pagos y comprobantes numeran de forma global). LINQ sobre la colección.
        private async Task<int> SiguientePagoIdAsync()
        {
            var m = await Col<Compra>(AerolineaMongoContext.Colecciones.Compras).AsQueryable()
                .SelectMany(c => c.pagos).Select(x => x.idSql).OrderByDescending(x => x).Take(1).ToListAsync();
            return m.Count == 0 ? 1 : m[0] + 1;
        }

        public async Task<ResultadoPago> PagarAsync(string reservaId, string metodo, string marca, string numeroTarjeta, string titular)
        {
            var colReservas = Col<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
            var colCompras = Col<Compra>(AerolineaMongoContext.Colecciones.Compras);

            await ExpirarVencidasAsync();

            var reserva = await colReservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null) return new ResultadoPago { Mensaje = "La reserva no existe." };
            if (reserva.estado != "PENDIENTE")
                return new ResultadoPago { Mensaje = reserva.estado == "EXPIRADA" ? "La reserva venció y los asientos fueron liberados." : "La reserva no está pendiente de pago." };

            var compra = await colCompras.Find(c => c.reservaId == reservaId && c.estado == "PENDIENTE").FirstOrDefaultAsync();
            if (compra == null) return new ResultadoPago { Mensaje = "No hay una compra pendiente para esta reserva." };

            var ultimos = numeroTarjeta.Substring(numeroTarjeta.Length - 4);
            var codigoOperacion = "SIM-" + reserva.codigoReserva + "-" + (compra.pagos.Count + 1).ToString("D2");
            bool rechazado = ultimos == "0000";          // regla de la simulación

            var pago = new Pago
            {
                idSql = await SiguientePagoIdAsync(),
                fechaPago = DateTime.UtcNow,
                importe = compra.importe,
                estado = rechazado ? "RECHAZADO" : "APROBADO",
                metodoPago = metodo,
                marcaTarjeta = marca,
                ultimosCuatroDigitos = ultimos,
                nombreTitular = titular,
                codigoOperacion = codigoOperacion,
                esSimulado = true,
                mensajeResultado = rechazado ? "Pago simulado rechazado: la tarjeta termina en 0000." : "Pago simulado aprobado."
            };

            if (rechazado)
            {
                await colCompras.UpdateOneAsync(c => c._id == compra._id, Builders<Compra>.Update.Push(c => c.pagos, pago));
                return new ResultadoPago { Mensaje = "Pago rechazado (simulación): la tarjeta termina en 0000. Use otra tarjeta; la reserva sigue vigente." };
            }

            // Pago aprobado: la compra pasa a PAGADA solo si seguía PENDIENTE (evita pagar dos veces o pagar una vencida)
            var res = await colCompras.UpdateOneAsync(c => c._id == compra._id && c.estado == "PENDIENTE",
                Builders<Compra>.Update.Push(c => c.pagos, pago).Set(c => c.estado, "PAGADA"));
            if (res.ModifiedCount == 0)
                return new ResultadoPago { Mensaje = "La compra ya no está pendiente de pago." };

            await colReservas.UpdateOneAsync(r => r._id == reservaId,
                Builders<Reserva>.Update.Set(r => r.estado, "CONFIRMADA").Set(r => r.fechaExpiracion, null));
            await Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones)
                .UpdateManyAsync(a => a.reservaId == reservaId && a.estado == "PENDIENTE",
                    Builders<Asignacion>.Update.Set(a => a.estado, "CONFIRMADA"));

            await EmitirComprobanteAsync(compra._id, "CONFIRMACION", "CNF-", null);
            await EmitirComprobanteAsync(compra._id, "FACTURA", "ACAD-", null);

            return new ResultadoPago { Aprobado = true, Mensaje = "Pago aprobado (simulación). Código de operación " + pago.codigoOperacion + "." };
        }

        // Número consecutivo por tipo: CNF-000001, ACAD-000001, NC-000001 (se agrega al arreglo "comprobantes" de la compra)
        private async Task<Comprobante> EmitirComprobanteAsync(string compraId, string tipo, string prefijo, decimal? importe)
        {
            var colCompras = Col<Compra>(AerolineaMongoContext.Colecciones.Compras);
            var todos = colCompras.AsQueryable().SelectMany(c => c.comprobantes);

            var maxId = await todos.Select(x => x.idSql).OrderByDescending(x => x).Take(1).ToListAsync();
            var delTipo = await todos.Where(x => x.tipo == tipo).Select(x => x.numero).ToListAsync();

            int consecutivo = 1;
            foreach (var num in delTipo)
            {
                if (int.TryParse(num.Substring(prefijo.Length), out var n) && n >= consecutivo) consecutivo = n + 1;
            }

            var item = new Comprobante
            {
                idSql = (maxId.Count == 0 ? 0 : maxId[0]) + 1,
                tipo = tipo,
                numero = prefijo + consecutivo.ToString("D6"),
                fechaEmision = DateTime.UtcNow,
                estado = "EMITIDO",
                importe = importe
            };
            await colCompras.UpdateOneAsync(c => c._id == compraId, Builders<Compra>.Update.Push(c => c.comprobantes, item));
            return item;
        }

        // ---------- Cancelación y reembolso (pantalla 14) ----------

        public async Task<ResultadoCancelacion> CancelarAsync(string reservaId)
        {
            var colReservas = Col<Reserva>(AerolineaMongoContext.Colecciones.Reservas);
            var colAsig = Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones);
            var colCompras = Col<Compra>(AerolineaMongoContext.Colecciones.Compras);

            var reserva = await colReservas.Find(r => r._id == reservaId).FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("La reserva no existe.");
            if (reserva.estado != "PENDIENTE" && reserva.estado != "CONFIRMADA")
                throw new InvalidOperationException("Solo se pueden cancelar reservas pendientes o confirmadas.");

            var asignaciones = await colAsig.Find(a => a.reservaId == reservaId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA")).ToListAsync();
            var resultado = new ResultadoCancelacion();

            if (reserva.estado == "CONFIRMADA")
            {
                // La primera salida decide el porcentaje (el vuelo ya lleva su frecuencia embebida)
                DateTime? primera = null;
                var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
                var vuelos = await Col<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(x => vueloIds.Contains(x._id)).ToListAsync();
                foreach (var v in vuelos)
                {
                    var f = new FrecuenciaRuta { idSql = v.frecuencia.idSql, diaSemana = v.frecuencia.diaSemana, horaSalida = v.frecuencia.horaSalida, horaLlegada = v.frecuencia.horaLlegada };
                    var salida = PoliticasAerolinea.Salida(v, f);
                    if (primera == null || salida < primera) primera = salida;
                }

                resultado.PorcentajeReembolso = primera == null ? 0 : PoliticasAerolinea.PorcentajeReembolso(primera.Value, DateTime.Now);
                if (resultado.PorcentajeReembolso == 0)
                    throw new InvalidOperationException("No se permite cancelar con menos de 24 horas de anticipación: no hay reembolso.");
            }

            var compra = await colCompras.Find(c => c.reservaId == reservaId && (c.estado == "PENDIENTE" || c.estado == "PAGADA")).FirstOrDefaultAsync();

            await colReservas.UpdateOneAsync(r => r._id == reservaId, Builders<Reserva>.Update.Set(r => r.estado, "CANCELADA").Set(r => r.fechaExpiracion, null));
            await colAsig.UpdateManyAsync(a => a.reservaId == reservaId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA"),
                Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));

            // El check-in (embebido en la asignación) de las asignaciones canceladas se anula
            await colAsig.UpdateManyAsync(
                Builders<Asignacion>.Filter.Eq(a => a.reservaId, reservaId) & Builders<Asignacion>.Filter.Eq("checkIn.estado", "COMPLETADO"),
                Builders<Asignacion>.Update.Set("checkIn.estado", "ANULADO"));

            if (compra != null)
            {
                await colCompras.UpdateOneAsync(c => c._id == compra._id, Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));
                if (compra.estado == "PAGADA")
                {
                    resultado.Reembolso = Math.Round(compra.importe * resultado.PorcentajeReembolso / 100m, 2);

                    // Los pagos APROBADOS (elementos del arreglo) pasan a REVERSADO
                    var opciones = new UpdateOptions
                    {
                        ArrayFilters = new[] { new BsonDocumentArrayFilterDefinition<BsonDocument>(new BsonDocument("p.estado", "APROBADO")) }
                    };
                    await colCompras.UpdateOneAsync(c => c._id == compra._id,
                        Builders<Compra>.Update.Set("pagos.$[p].estado", "REVERSADO")
                            .Set("pagos.$[p].mensajeResultado", "Pago simulado reversado por cancelación (" + resultado.PorcentajeReembolso + " %)."),
                        opciones);
                    await EmitirComprobanteAsync(compra._id, "NOTA_CREDITO", "NC-", resultado.Reembolso);
                }
            }
            return resultado;
        }

        // ---------- Datos de apoyo para las listas (se copian a ViewData/ViewBag en el controlador) ----------

        public async Task<Dictionary<string, object>> ContextoAsync(IEnumerable<Reserva> reservas)
        {
            var ids = reservas.Select(r => r._id).ToList();
            var asignaciones = ids.Count == 0 ? new List<Asignacion>()
                : await Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones).Find(a => ids.Contains(a.reservaId)).ToListAsync();
            var compras = ids.Count == 0 ? new List<Compra>()
                : await Col<Compra>(AerolineaMongoContext.Colecciones.Compras).Find(c => ids.Contains(c.reservaId)).ToListAsync();

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0 ? new List<Vuelo>()
                : await Col<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => vueloIds.Contains(v._id)).ToListAsync();
            var pasIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajeros = pasIds.Count == 0 ? new List<Pasajero>()
                : await Col<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros).Find(p => pasIds.Contains(p._id!)).ToListAsync();

            return new Dictionary<string, object>
            {
                ["Asignaciones"] = asignaciones.GroupBy(a => a.reservaId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.idSql).ToList()),
                ["Compras"] = compras.GroupBy(c => c.reservaId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.idSql).First()),
                ["VuelosDic"] = vuelos.ToDictionary(v => v._id),
                ["PasajerosDic"] = pasajeros.ToDictionary(p => p._id!),
                ["CheckIns"] = asignaciones.Where(a => a.TieneCheckIn).Select(a => a._id).ToHashSet(),
                ["Rutas"] = await _vuelos.RutasAsync(),
                ["AeropuertosDic"] = await _vuelos.AeropuertosAsync(),
                ["Aeronaves"] = await _vuelos.AeronavesAsync()
            };
        }

        // ---------- Check-in (pantalla 15) ----------

        public async Task CheckInAsync(string asignacionId)
        {
            var colAsig = Col<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones);
            var asignacion = await colAsig.Find(a => a._id == asignacionId).FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("La asignación no existe.");
            if (asignacion.estado != "CONFIRMADA")
                throw new InvalidOperationException("Solo se puede hacer check-in de reservas pagadas y confirmadas.");
            if (asignacion.TieneCheckIn)
                throw new InvalidOperationException("Este pasajero ya realizó el check-in.");

            var vuelo = await Col<Vuelo>(AerolineaMongoContext.Colecciones.Vuelos).Find(v => v._id == asignacion.vueloId).FirstAsync();
            var frec = new FrecuenciaRuta { idSql = vuelo.frecuencia.idSql, diaSemana = vuelo.frecuencia.diaSemana, horaSalida = vuelo.frecuencia.horaSalida, horaLlegada = vuelo.frecuencia.horaLlegada };
            var horas = (PoliticasAerolinea.Salida(vuelo, frec) - DateTime.Now).TotalHours;

            if (horas > PoliticasAerolinea.HorasAperturaCheckIn)
                throw new InvalidOperationException("El check-in abre 7 días antes de la salida.");
            if (horas < PoliticasAerolinea.HorasCierreCheckIn)
                throw new InvalidOperationException("El check-in cerró 2 horas antes de la salida.");

            // idSql del check-in (LINQ sobre las asignaciones que ya lo tienen)
            var maximo = await colAsig.AsQueryable().Where(a => a.checkIn != null).Select(a => a.checkIn!.idSql).OrderByDescending(x => x).Take(1).ToListAsync();
            var registro = new CheckInEmb { idSql = (maximo.Count == 0 ? 0 : maximo[0]) + 1, fechaRegistro = DateTime.UtcNow, estado = "COMPLETADO" };

            // Solo se registra si todavía no tiene check-in o estaba anulado (evita el doble check-in)
            var filtro = Builders<Asignacion>.Filter.Eq(a => a._id, asignacionId)
                       & (Builders<Asignacion>.Filter.Eq(a => a.checkIn, null) | Builders<Asignacion>.Filter.Eq("checkIn.estado", "ANULADO"));
            var res = await colAsig.UpdateOneAsync(filtro, Builders<Asignacion>.Update.Set(a => a.checkIn, registro));
            if (res.ModifiedCount == 0)
                throw new InvalidOperationException("Este pasajero ya realizó el check-in.");
        }
    }
}
