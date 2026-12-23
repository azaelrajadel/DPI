using System;
using System.Collections.Generic;
using System.Web.Mvc;

namespace DPI.Controllers
{
    // Ayuda del programa (manual de usuario en español), con el mismo patrón que la ayuda de Dimodu y DiAlma: una página
    // por tema en Views\Ayuda y un marco propio (_LayoutAyuda) con un menú lateral de páginas de ayuda. Sirve de ayuda de
    // pantalla (el enlace "Ayuda" de _Layout abre la página de la pantalla actual, Pantalla) y de manual completo (Index).
    // Se llama Help y no Ayuda porque la carpeta física ~/Ayuda contiene el manual antiguo de otro programa.
    // Sin [Authorize]: la ayuda se puede abrir también sin sesión.
    [AllowAnonymous]
    public class HelpController : Controller
    {
        // Pantalla del programa ("Controlador/Accion", sin distinguir mayúsculas) -> acción de ayuda de su página.
        private static readonly Dictionary<string, string> PaginaDePantalla = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Proyecto/Index", "Proyectos" },
            { "Proyecto/Nuevo", "Proyectos" },
            { "Proyecto/DatosGenerales", "Proyectos" },
            { "Articulo/Index", "Maestro" },
            { "RowData/Datos", "RowData" },
            { "Warehouse/Actualizar", "Actualizar" },
            { "Parametros/Index", "Parametros" },
            { "Articulo/Resumen", "DatosCalculados" },
            { "RowData/Relaciones", "DatosCalculados" },
            { "RowData/Resumen", "DatosCalculados" },
            { "Warehouse/Ubicar", "Algoritmo" },
            { "Warehouse/Ubicaciones", "Resultados" },
        };

        // Acción de ayuda de una pantalla del programa; null si no tiene página propia.
        public static string PaginaDe(string pantalla)
        {
            string pagina;
            return !string.IsNullOrEmpty(pantalla) && PaginaDePantalla.TryGetValue(pantalla, out pagina) ? pagina : null;
        }

        // GET: Help/Pantalla?origen=Controlador/Accion — abre la página de esa pantalla, o el índice si no tiene.
        // Solo redirige a acciones de este controlador (nunca a una URL recibida).
        public ActionResult Pantalla(string origen)
        {
            return RedirectToAction(PaginaDe(origen) ?? "Index");
        }

        public ActionResult Index() { return Pagina("Index"); }
        public ActionResult Proyectos() { return Pagina("Proyectos"); }
        public ActionResult Maestro() { return Pagina("Maestro"); }
        public ActionResult RowData() { return Pagina("RowData"); }
        public ActionResult Importacion() { return Pagina("Importacion"); }
        public ActionResult Actualizar() { return Pagina("Actualizar"); }
        public ActionResult Parametros() { return Pagina("Parametros"); }
        public ActionResult DatosCalculados() { return Pagina("DatosCalculados"); }
        public ActionResult Algoritmo() { return Pagina("Algoritmo"); }
        public ActionResult Resultados() { return Pagina("Resultados"); }
        public ActionResult Variables() { return Pagina("Variables"); }
        public ActionResult Mensajes() { return Pagina("Mensajes"); }

        private ActionResult Pagina(string pagina)
        {
            return View("~/Views/Ayuda/" + pagina + ".cshtml");
        }
    }
}
