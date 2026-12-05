using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Lógica de las pantallas 8, 9 y 10: vuelo vendible, mapa de asientos, validación de la selección y de los pasajeros.
    // Los métodos "Datos..." devuelven un diccionario que el controlador copia a ViewData (sin ViewModels).
    public class ServicioSeleccion
    {
        private readonly AerolineaMongoContext _context;
        private readonly ServicioVuelos _vuelos;
        private readonly IReloj _reloj;

        public ServicioSeleccion(AerolineaMongoContext context, ServicioVuelos vuelos, IReloj reloj)
        {
            _context = context;
            _vuelos = vuelos;
            _reloj = reloj;
        }

        // Vuelo PROGRAMADO/CONFIRMADO con aeronave asignada (RNP-01). Si no se puede vender, devuelve el motivo.
        public async Task<(Vuelo? Vuelo, Aeronave? Aeronave, string? Error)> VueloVendibleAsync(string? id)
        {
            var vuelo = await _vuelos.VueloOperativoAsync(id);
            if (vuelo == null) return (null, null, "El vuelo seleccionado no está disponible.");

            var aeronave = await _vuelos.AeronaveAsync(vuelo.aeronaveId);
            if (aeronave == null) return (vuelo, null, "Este vuelo aún no tiene aeronave asignada; sus asientos no pueden reservarse.");
            return (vuelo, aeronave, null);
        }

        // Mensaje cuando no alcanzan los asientos para los pasajeros pedidos (null si alcanzan)
        public static string? MensajeSinCupo(int disponibles, int pasajeros)
        {
            if (disponibles >= pasajeros) return null;
            return disponibles == 0
                ? "No quedan asientos disponibles en este vuelo."
                : "Solo quedan " + disponibles + " asiento(s) y usted necesita " + pasajeros + ".";
        }

        // Datos para _BarraVuelo y _MapaAsientos
        public async Task<Dictionary<string, object>> DatosMapaAsync(Vuelo vuelo, Aeronave aeronave, int pasajeros, List<int>? preseleccion)
        {
            var rutas = await _vuelos.RutasAsync();
            var aeropuertos = await _vuelos.AeropuertosAsync();
            var ruta = rutas[vuelo.rutaId];
            var estados = await _vuelos.EstadosAsientosAsync(vuelo._id);

            return new Dictionary<string, object>
            {
                ["AeropuertoOrigen"] = aeropuertos[ruta.aeropuertoOrigenId],
                ["AeropuertoDestino"] = aeropuertos[ruta.aeropuertoDestinoId],
                ["Frecuencia"] = ruta.frecuencias.First(f => f.idSql == vuelo.frecuenciaId),
                ["Aeronave"] = aeronave,
                ["Estados"] = estados,
                ["Capacidad"] = aeronave.modelo.capacidadAsientos,
                ["Disponibles"] = Math.Max(aeronave.modelo.capacidadAsientos - estados.Count, 0),
                ["Pasajeros"] = pasajeros,
                ["Seleccionable"] = true,     // aquí los asientos verdes sí se pueden elegir
                ["Preseleccion"] = preseleccion ?? Enumerable.Repeat(0, pasajeros).ToList()
            };
        }

        // Pantalla 9 y 10: lo anterior más el vuelo y los códigos de asiento elegidos
        public async Task<Dictionary<string, object>> DatosPasajerosAsync(Vuelo vuelo, Aeronave aeronave, int cantidad, List<int> asientos)
        {
            var datos = await DatosMapaAsync(vuelo, aeronave, cantidad, null);
            datos["Vuelo"] = vuelo;
            datos["CodigosAsiento"] = asientos.Select(n => aeronave.asientos.First(a => a.numeroAsiento == n).codigo).ToList();
            return datos;
        }

        // Totales del resumen (el precio ya incluye IVA 15 %)
        public async Task<Dictionary<string, object>> DatosResumenAsync(Vuelo vuelo, int cantidad)
        {
            var rutas = await _vuelos.RutasAsync();
            var tarifa = rutas[vuelo.rutaId].tarifaReferencial;
            var total = tarifa * cantidad;
            var (subtotal, iva) = PoliticasAerolinea.SepararIva(total);
            return new Dictionary<string, object>
            {
                ["Tarifa"] = tarifa,
                ["Subtotal"] = subtotal,
                ["Iva"] = iva,
                ["Total"] = total
            };
        }

        // RNP-04: el servidor REVALIDA la selección. Devuelve el error (o null) y los asientos que se pueden conservar al redibujar el mapa.
        public async Task<(string? Error, List<int> Conservar)> ValidarSeleccionAsync(Vuelo vuelo, Aeronave aeronave, int pasajeros, List<int> asientos)
        {
            var estados = await _vuelos.EstadosAsientosAsync(vuelo._id);
            var error = ReglasNegocio.ValidarSeleccionAsientos(aeronave, pasajeros, asientos, estados);

            var conservar = Enumerable.Range(0, pasajeros)
                .Select(i => i < asientos.Count && ReglasNegocio.AsientoValido(aeronave, asientos[i]) && !estados.ContainsKey(asientos[i]) ? asientos[i] : 0)
                .ToList();
            return (error, conservar);
        }

        // RF-017 y RF-024: normaliza, valida formato y evita documentos repetidos o un pasajero con dos asientos en el mismo vuelo
        public async Task<List<ErrorValidacion>> ValidarPasajerosAsync(List<Pasajero> pasajeros, string vueloId)
        {
            var errores = new List<ErrorValidacion>();
            var colPasajeros = _context.Coleccion<Pasajero>(AerolineaMongoContext.Colecciones.Pasajeros);
            var colAsignaciones = _context.Coleccion<Asignacion>(AerolineaMongoContext.Colecciones.Asignaciones);

            for (int i = 0; i < pasajeros.Count; i++)
            {
                var p = pasajeros[i];
                var prefijo = "pasajeros[" + i + "].";
                ReglasNegocio.NormalizarPasajero(p);

                var erroresFormato = ReglasNegocio.ValidarFormatoPasajero(p, prefijo, _reloj.Ahora);
                errores.AddRange(erroresFormato);
                bool documentoConError = erroresFormato.Any(e => e.Campo == prefijo + "numeroDocumento");

                // No repetir el mismo documento en la misma reserva
                for (int j = 0; j < i; j++)
                {
                    if (pasajeros[j].tipoDocumentoCodigo == p.tipoDocumentoCodigo && pasajeros[j].numeroDocumento == p.numeroDocumento
                        && !string.IsNullOrEmpty(p.numeroDocumento))
                    {
                        errores.Add(new ErrorValidacion(prefijo + "numeroDocumento", "Este documento ya fue ingresado para otro pasajero de esta reserva."));
                        documentoConError = true;
                        break;
                    }
                }

                // Un pasajero no puede tener dos asientos vigentes en el mismo vuelo (RF-017)
                if (!documentoConError)
                {
                    var codigoDoc = p.tipoDocumentoCodigo;
                    var numeroDoc = p.numeroDocumento;
                    var existente = await colPasajeros.Find(x => x.tipoDocumento!.codigo == codigoDoc && x.numeroDocumento == numeroDoc).FirstOrDefaultAsync();
                    if (existente != null)
                    {
                        bool yaTieneAsiento = await colAsignaciones
                            .Find(a => a.pasajeroId == existente._id && a.vueloId == vueloId && (a.estado == "PENDIENTE" || a.estado == "CONFIRMADA"))
                            .AnyAsync();
                        if (yaTieneAsiento)
                            errores.Add(new ErrorValidacion(prefijo + "numeroDocumento", "Este pasajero ya tiene un asiento en este vuelo."));
                    }
                }
            }
            return errores;
        }
    }
}
