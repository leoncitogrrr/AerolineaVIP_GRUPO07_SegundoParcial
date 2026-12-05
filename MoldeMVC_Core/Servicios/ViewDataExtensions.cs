using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace MoldeMVC_Core.Servicios
{
    public static class ViewDataExtensions
    {
        // Copia a ViewData (lo que las vistas leen como ViewBag) los datos que armó un servicio
        public static void Cargar(this ViewDataDictionary viewData, Dictionary<string, object> datos)
        {
            foreach (var kv in datos) viewData[kv.Key] = kv.Value;
        }
    }
}
