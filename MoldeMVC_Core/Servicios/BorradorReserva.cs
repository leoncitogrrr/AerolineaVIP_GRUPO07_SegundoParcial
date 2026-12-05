using System.Globalization;

namespace MoldeMVC_Core.Servicios
{
    // Borrador TEMPORAL de la reserva (pantallas 8 a 10) guardado en la sesión.
    // Cada dato va en su propia clave de texto: no se serializa ningún objeto (sin JSON).
    public static class BorradorReserva
    {
        private const string Vuelo = "res_vueloId";
        private const string Cantidad = "res_pasajeros";
        private const string Asientos = "res_asientos";
        private const string Clave = "res_clave";

        // ----- Selección de asientos (pantalla 8) -----

        public static void GuardarSeleccion(ISession sesion, string vueloId, int pasajeros, List<int> asientos)
        {
            sesion.SetString(Vuelo, vueloId);
            sesion.SetInt32(Cantidad, pasajeros);
            sesion.SetString(Asientos, string.Join(",", asientos));
            LimpiarPasajeros(sesion);
        }

        public static (string? VueloId, int Cantidad, List<int> Asientos) LeerSeleccion(ISession sesion)
        {
            var vueloId = sesion.GetString(Vuelo);
            var cantidad = sesion.GetInt32(Cantidad) ?? 0;
            var texto = sesion.GetString(Asientos);
            var asientos = new List<int>();
            if (!string.IsNullOrEmpty(texto))
            {
                foreach (var parte in texto.Split(','))
                {
                    if (int.TryParse(parte, out var n)) asientos.Add(n);
                }
            }

            if (string.IsNullOrEmpty(vueloId) || cantidad < 1 || asientos.Count != cantidad)
                return (null, 0, new List<int>());
            return (vueloId, cantidad, asientos);
        }

        // ----- Datos de pasajeros (pantalla 9): una clave por campo -----

        public static void GuardarPasajeros(ISession sesion, List<Models.Pasajero> pasajeros)
        {
            LimpiarPasajeros(sesion);
            sesion.SetInt32("res_pcount", pasajeros.Count);
            for (int i = 0; i < pasajeros.Count; i++)
            {
                var p = pasajeros[i];
                sesion.SetString("res_p" + i + "_tipo", p.tipoDocumentoCodigo);
                sesion.SetString("res_p" + i + "_doc", p.numeroDocumento ?? "");
                sesion.SetString("res_p" + i + "_nom", p.nombres ?? "");
                sesion.SetString("res_p" + i + "_ape", p.apellidos ?? "");
                sesion.SetString("res_p" + i + "_nac", p.fechaNacimiento == null ? "" : p.fechaNacimiento.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                sesion.SetString("res_p" + i + "_cor", p.correo ?? "");
                sesion.SetString("res_p" + i + "_tel", p.telefono ?? "");
            }
        }

        // null si no hay datos guardados o la cantidad ya no coincide con la selección de asientos
        public static List<Models.Pasajero>? LeerPasajeros(ISession sesion, int cantidad)
        {
            var guardados = sesion.GetInt32("res_pcount") ?? 0;
            if (cantidad < 1 || guardados != cantidad) return null;

            var lista = new List<Models.Pasajero>();
            for (int i = 0; i < guardados; i++)
            {
                var nacimiento = sesion.GetString("res_p" + i + "_nac");
                var p = new Models.Pasajero
                {
                    tipoDocumentoCodigo = sesion.GetString("res_p" + i + "_tipo") ?? "CEDULA",
                    numeroDocumento = sesion.GetString("res_p" + i + "_doc") ?? "",
                    nombres = sesion.GetString("res_p" + i + "_nom") ?? "",
                    apellidos = sesion.GetString("res_p" + i + "_ape") ?? "",
                    correo = sesion.GetString("res_p" + i + "_cor"),
                    telefono = sesion.GetString("res_p" + i + "_tel")
                };
                if (!string.IsNullOrEmpty(nacimiento) && DateTime.TryParseExact(nacimiento, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                    p.fechaNacimiento = fecha;
                lista.Add(p);
            }
            return lista;
        }

        // Formulario inicial: un pasajero en blanco por asiento
        public static List<Models.Pasajero> PasajerosIniciales(int cantidad)
        {
            return Enumerable.Range(0, cantidad).Select(_ => new Models.Pasajero { tipoDocumentoCodigo = "CEDULA" }).ToList();
        }

        public static void LimpiarPasajeros(ISession sesion)
        {
            var guardados = sesion.GetInt32("res_pcount") ?? 0;
            for (int i = 0; i < Math.Max(guardados, 7); i++)
            {
                foreach (var sufijo in new[] { "_tipo", "_doc", "_nom", "_ape", "_nac", "_cor", "_tel" })
                    sesion.Remove("res_p" + i + sufijo);
            }
            sesion.Remove("res_pcount");
        }

        // ----- Clave de idempotencia (RF-034): la misma durante todo el proceso, así un doble clic no crea dos reservas -----

        public static string ClaveIdempotencia(ISession sesion)
        {
            var clave = sesion.GetString(Clave);
            if (string.IsNullOrEmpty(clave))
            {
                clave = Guid.NewGuid().ToString();
                sesion.SetString(Clave, clave);
            }
            return clave;
        }

        public static void QuitarClave(ISession sesion) => sesion.Remove(Clave);

        public static void LimpiarTodo(ISession sesion)
        {
            LimpiarPasajeros(sesion);
            foreach (var k in new[] { Vuelo, Cantidad, Asientos, Clave }) sesion.Remove(k);
        }
    }
}
