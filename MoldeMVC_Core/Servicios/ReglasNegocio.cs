using System.Text.RegularExpressions;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Servicios
{
    // Error de una regla: campo del formulario (clave de ModelState) y mensaje para el usuario
    public class ErrorValidacion
    {
        public string Campo { get; set; }
        public string Mensaje { get; set; }

        public ErrorValidacion(string campo, string mensaje)
        {
            Campo = campo;
            Mensaje = mensaje;
        }
    }

    // Reglas de negocio PURAS (sin base de datos): reciben datos y devuelven el resultado.
    // Los servicios las usan y las pruebas unitarias (XUnit) las verifican directamente.
    public static class ReglasNegocio
    {
        public static readonly string[] EstadosVuelo = { "PROGRAMADO", "CONFIRMADO", "CANCELADO", "COMPLETADO" };

        // ---------- Calendario de operación (RF-011) ----------

        // 1 = lunes ... 7 = domingo
        public static int DiaSemana(DateTime fecha) => ((int)fecha.DayOfWeek + 6) % 7 + 1;

        public static bool EsDiaDeOperacion(DateTime fecha, IEnumerable<FrecuenciaRuta> frecuencias)
        {
            var dia = DiaSemana(fecha);
            return frecuencias.Any(f => f.activa && f.diaSemana == dia);
        }

        // ---------- Capacidad y asientos (RF-015, RF-017, PU-01, PU-04) ----------

        public static bool CantidadPasajerosValida(int cantidad) => cantidad >= 1 && cantidad <= PoliticasAerolinea.MaximoPasajeros;

        // PU-01: nunca se ocupa más de la capacidad de la aeronave ni más de 7 pasajeros por reserva
        public static bool HayCupo(int capacidad, int ocupados, int solicitados)
        {
            return CantidadPasajerosValida(solicitados) && ocupados + solicitados <= capacidad;
        }

        // PU-04: el asiento debe existir en la aeronave
        public static bool AsientoValido(Aeronave aeronave, int numeroAsiento)
        {
            return aeronave.asientos.Any(a => a.numeroAsiento == numeroAsiento);
        }

        // Valida la selección completa de asientos. Devuelve el mensaje de error o null si todo está bien.
        // ocupados = número de asiento -> estado, de los asientos que ya ocupan inventario.
        public static string? ValidarSeleccionAsientos(Aeronave aeronave, int pasajeros, IList<int> asientos, IDictionary<int, string> ocupados)
        {
            if (asientos.Count != pasajeros)
                return "Falta asignar el asiento de todos los pasajeros.";
            if (asientos.Distinct().Count() != asientos.Count)
                return "No se permite el mismo asiento para dos pasajeros.";
            if (asientos.Any(n => !AsientoValido(aeronave, n)))
                return "Uno de los asientos no existe en la aeronave.";

            // Concurrencia: alguien pudo ocupar el asiento mientras el cliente decidía
            var tomados = asientos.Where(n => ocupados.ContainsKey(n)).ToList();
            if (tomados.Count > 0)
            {
                var codigos = tomados.Select(n => aeronave.asientos.First(a => a.numeroAsiento == n).codigo);
                return (tomados.Count == 1 ? "El asiento " : "Los asientos ") + string.Join(", ", codigos)
                     + (tomados.Count == 1 ? " acaba de ser ocupado. Seleccione otro." : " acaban de ser ocupados. Seleccione otros.");
            }
            return null;
        }

        // ---------- Estados (RF-023, PU-05, PU-06) ----------

        // PENDIENTE -> CONFIRMADA | EXPIRADA | CANCELADA ; CONFIRMADA -> CANCELADA ; los demás son finales
        public static bool TransicionReservaPermitida(string desde, string hacia)
        {
            return desde switch
            {
                "PENDIENTE" => hacia == "CONFIRMADA" || hacia == "EXPIRADA" || hacia == "CANCELADA",
                "CONFIRMADA" => hacia == "CANCELADA",
                _ => false
            };
        }

        // PU-06: una compra solo cuenta como pagada si su estado es PAGADA y existe un pago APROBADO.
        public static bool CompraPagada(Compra compra)
        {
            return compra.estado == "PAGADA" && compra.pagos.Any(p => p.estado == "APROBADO");
        }

        // Un pago con tarjeta que termina en 0000 se rechaza (regla de la simulación, RF-027)
        public static bool PagoSimuladoRechazado(string ultimosCuatroDigitos) => ultimosCuatroDigitos == "0000";

        // ---------- Pasajeros (RF-024, PU-08) ----------

        public static void NormalizarPasajero(Pasajero p)
        {
            p.numeroDocumento = (p.numeroDocumento ?? "").Trim().ToUpper();
            p.nombres = (p.nombres ?? "").Trim();
            p.apellidos = (p.apellidos ?? "").Trim();
        }

        // Formato del documento y de la fecha de nacimiento. 'prefijo' es la clave del formulario, p. ej. "pasajeros[0]."
        public static List<ErrorValidacion> ValidarFormatoPasajero(Pasajero p, string prefijo, DateTime hoy)
        {
            var errores = new List<ErrorValidacion>();
            var documento = p.numeroDocumento ?? "";

            if (p.tipoDocumentoCodigo != "CEDULA" && p.tipoDocumentoCodigo != "PASAPORTE")
            {
                errores.Add(new ErrorValidacion(prefijo + "tipoDocumentoCodigo", "Seleccione Cédula o Pasaporte."));
            }
            else if (p.tipoDocumentoCodigo == "CEDULA" && !Regex.IsMatch(documento, @"^\d{10}$"))
            {
                errores.Add(new ErrorValidacion(prefijo + "numeroDocumento", "La cédula debe tener 10 dígitos."));
            }
            else if (p.tipoDocumentoCodigo == "PASAPORTE" && !Regex.IsMatch(documento, @"^[A-Z0-9]{5,20}$"))
            {
                errores.Add(new ErrorValidacion(prefijo + "numeroDocumento", "El pasaporte debe tener de 5 a 20 caracteres alfanuméricos."));
            }

            if (p.fechaNacimiento != null && (p.fechaNacimiento.Value.Date <= new DateTime(1900, 1, 1) || p.fechaNacimiento.Value.Date > hoy.Date))
            {
                errores.Add(new ErrorValidacion(prefijo + "fechaNacimiento", "La fecha de nacimiento debe ser posterior al 01/01/1900 y no futura."));
            }
            return errores;
        }

        // ---------- Pago con tarjeta simulado (RF-025, RF-026) ----------

        public static string LimpiarNumeroTarjeta(string? numero) => Regex.Replace(numero ?? "", @"[\s-]", "");

        public static List<ErrorValidacion> ValidarTarjeta(string? metodo, string? marca, string numeroTarjeta, string nombreTitular, string vencimiento, string cvv,
                                                           ICollection<string> metodosVigentes, ICollection<string> marcasVigentes, DateTime hoy)
        {
            var errores = new List<ErrorValidacion>();

            if (!metodosVigentes.Contains(metodo ?? ""))
                errores.Add(new ErrorValidacion("metodoPago", "Seleccione un método de pago."));
            if (!marcasVigentes.Contains(marca ?? ""))
                errores.Add(new ErrorValidacion("marcaTarjeta", "Seleccione la marca de la tarjeta."));
            if (!Regex.IsMatch(numeroTarjeta, @"^\d{13,19}$"))
                errores.Add(new ErrorValidacion("numeroTarjeta", "El número de tarjeta debe tener entre 13 y 19 dígitos."));
            if (!Regex.IsMatch(nombreTitular, @"^[A-ZÁÉÍÓÚÜÑ ]{3,60}$"))
                errores.Add(new ErrorValidacion("nombreTitular", "Ingrese el nombre del titular (solo letras)."));
            if (!Regex.IsMatch(cvv, @"^\d{3,4}$"))
                errores.Add(new ErrorValidacion("cvv", "El código de seguridad debe tener 3 o 4 dígitos."));

            var m = Regex.Match(vencimiento, @"^(0[1-9]|1[0-2])/(\d{2})$");
            if (!m.Success)
            {
                errores.Add(new ErrorValidacion("vencimiento", "Use el formato MM/AA."));
            }
            else
            {
                var ultimoDia = new DateTime(2000 + int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value), 1).AddMonths(1).AddDays(-1);
                if (ultimoDia < hoy.Date)
                    errores.Add(new ErrorValidacion("vencimiento", "La tarjeta está vencida."));
            }
            return errores;
        }

        // ---------- Check-in (RF-035 a RF-037) ----------

        // Devuelve el motivo si NO se puede hacer check-in con 'horasParaSalida' horas de anticipación; null si está dentro de la ventana
        public static string? ValidarVentanaCheckIn(double horasParaSalida)
        {
            if (horasParaSalida > PoliticasAerolinea.HorasAperturaCheckIn) return "El check-in abre 7 días antes de la salida.";
            if (horasParaSalida < PoliticasAerolinea.HorasCierreCheckIn) return "El check-in cerró 2 horas antes de la salida.";
            return null;
        }

        // ---------- Itinerarios (PU-03) ----------

        // El tramo siguiente debe salir del aeropuerto donde llegó el anterior y después de su llegada
        public static string? ValidarContinuidad(string aeropuertoLlegadaAnterior, string aeropuertoSalidaSiguiente, DateTime llegadaAnterior, DateTime salidaSiguiente)
        {
            if (aeropuertoLlegadaAnterior != aeropuertoSalidaSiguiente)
                return "El tramo no es continuo: debe salir del aeropuerto donde llega el tramo anterior.";
            if (salidaSiguiente <= llegadaAnterior)
                return "El tramo no es continuo: debe salir después de la llegada del tramo anterior.";
            return null;
        }

        // ---------- Frecuencias y aeronaves (RF-019, RF-020) ----------

        public static (int Inicio, int Fin) Rango(string horaSalida, string horaLlegada)
        {
            return ((int)TimeSpan.Parse(horaSalida).TotalMinutes, (int)TimeSpan.Parse(horaLlegada).TotalMinutes);
        }

        public static bool Traslapan((int Inicio, int Fin) a, (int Inicio, int Fin) b) => a.Inicio < b.Fin && b.Inicio < a.Fin;

        public static string? ValidarFrecuencia(int diaSemana, string? horaSalida, string? horaLlegada, IEnumerable<FrecuenciaRuta> existentes)
        {
            var formato = new Regex(@"^([01]\d|2[0-3]):[0-5]\d$");
            if (diaSemana < 1 || diaSemana > 7) return "Seleccione un día de la semana.";
            if (!formato.IsMatch(horaSalida ?? "") || !formato.IsMatch(horaLlegada ?? "")) return "Las horas deben tener el formato HH:mm.";
            if (string.CompareOrdinal(horaLlegada, horaSalida) <= 0) return "La hora de llegada debe ser posterior a la de salida.";
            if (existentes.Any(f => f.diaSemana == diaSemana && f.horaSalida.StartsWith(horaSalida!)))
                return "Ya existe una frecuencia para ese día y hora de salida.";
            return null;
        }

        // RF-020: una aeronave no disponible no recibe asignaciones nuevas (puede conservar la que ya tenía)
        public static bool AeronaveAsignable(string estadoAeronave, bool yaAsignadaAlVuelo)
        {
            return estadoAeronave == "DISPONIBLE" || yaAsignadaAlVuelo;
        }

        // RF-033 / RF-035: el pasajero solo accede a lo suyo; el counter puede atender cualquier reserva
        public static bool PuedeAcceder(string usuarioDuenio, string usuarioActual, bool esCounter)
        {
            return usuarioDuenio == usuarioActual || esCounter;
        }

        // ---------- Permisos (PU-07) ----------

        // permisosDelRol: valores "Modulo.Accion" que tiene el rol del usuario
        public static bool PermisoConcedido(bool esSuperusuario, IEnumerable<string> permisosDelRol, string modulo, string accion)
        {
            return esSuperusuario || permisosDelRol.Contains(Permisos.Valor(modulo, accion));
        }
    }
}
