using System.Linq;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using DPI.DAL.Repositorios;
using DPI.Servicios;

namespace DPI.Filters
{
    /// <summary>
    /// Exige un proyecto activo válido: el idProyecto de sesión debe existir en BD y pertenecer a la empresa del usuario.
    /// Si no (sin proyecto, proyecto eliminado en otra pestaña o ajeno) cierra el proyecto de sesión y redirige a
    /// Proyecto/Index, o devuelve un ProjectActionResult de error en JSON si la petición es AJAX.
    /// Con proyecto válido recalcula en cada petición el nivel del menú (MenuProyecto) y lo deja en
    /// HttpContext.Items["opMenu"] (siempre) y en Session["opMenu"] (solo si la sesión es escribible).
    /// </summary>
    public class ProyectoActivoAttribute : ActionFilterAttribute
    {
        public const string MensajeSinProyecto = "Seleccione un proyecto";
        public const string ClaveMenu = "opMenu";

        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            var http = filterContext.HttpContext;
            var sesion = http.Session;
            int? idProyecto = ProyectoSesion.IdProyecto(sesion);
            string idUsuario = idProyecto.HasValue ? ProyectoSesion.IdUsuario(sesion, http.User) : null;

            Proyecto proyecto = null;
            if (idProyecto.HasValue && !string.IsNullOrEmpty(idUsuario))
            {
                using (var ctx = new DPIEntities())
                    proyecto = ctx.Proyecto.AsNoTracking().FirstOrDefault(p => p.idProyecto == idProyecto.Value);
            }

            if (proyecto == null || !UsuariosDeLaEmpresa.Pertenece(proyecto.idUsuario, idUsuario))
            {
                // Con sesión de solo lectura no se escribe: la próxima petición con sesión escribible la cerrará.
                if (ProyectoSesion.Escribible(sesion))
                    ProyectoSesion.Cerrar(sesion);
                filterContext.Result = Rechazo(filterContext);
                return;
            }

            // Nivel del menú desde la BD (dos EXISTS): refleja Actualizar/Ubicar hechos en esta u otra pestaña.
            int opMenu;
            using (var db = new UnidadTrabajoDPI(proyecto.idProyecto))
                opMenu = MenuProyecto.Calcular(db);
            http.Items[ClaveMenu] = opMenu;
            if (ProyectoSesion.Escribible(sesion))
                sesion[ClaveMenu] = opMenu;

            filterContext.Controller.ViewBag.idProyecto = proyecto.idProyecto;
            base.OnActionExecuting(filterContext);
        }

        private static ActionResult Rechazo(ActionExecutingContext filterContext)
        {
            if (filterContext.HttpContext.Request.IsAjaxRequest())
            {
                return new JsonResult
                {
                    // El texto va también en ErrorMessage (lo leen los diálogos de error y mensajeDeRespuesta).
                    Data = new ProjectActionResult { Success = false, ActionType = "error", ActionMessage = MensajeSinProyecto, ErrorMessage = MensajeSinProyecto },
                    JsonRequestBehavior = JsonRequestBehavior.AllowGet
                };
            }
            return new RedirectToRouteResult(new RouteValueDictionary { { "controller", "Proyecto" }, { "action", "Index" } });
        }
    }
}
