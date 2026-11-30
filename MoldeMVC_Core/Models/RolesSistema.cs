namespace MoldeMVC_Core.Models
{
    // Nombres de los roles del sistema. Se usan en [Authorize(Roles = ...)] y en la inicialización de Identity.
    public static class RolesSistema
    {
        public const string Superusuario = "Superusuario";
        public const string Administrador = "Administrador";
        public const string Counter = "Counter";
        public const string Pasajero = "Pasajero";

        // Todos los roles que se crean al iniciar la aplicación
        public static readonly string[] Todos = { Superusuario, Administrador, Counter, Pasajero };

        // Atajos para [Authorize(Roles = RolesSistema.SoloGestion)]
        public const string SoloGestion = Superusuario + "," + Administrador;               // gestión de roles/usuarios (MOD-11)
        public const string Personal = Superusuario + "," + Administrador + "," + Counter;   // personal de la aerolínea

        // Roles que una persona puede elegir al registrarse SOLA (Superusuario/Administrador/Counter NO)
        public static readonly string[] RegistroPublico = { Pasajero };

        // Quiénes pueden comprar/reservar pasajes (el Administrador solo consulta)
        public const string CompraPasajes = Pasajero + "," + Counter;
    }

}