using System;
using System.Net;
using System.Web;
using System.Web.Helpers;
using System.Web.Mvc;
using DPI.Controllers;

namespace DPI.Filters
{
    /// <summary>
    /// Protección antiforgery (CSRF) de las peticiones que cambian datos (POST, PUT, DELETE, PATCH), incluidas las AJAX.
    /// Valida con <see cref="AntiForgery.Validate(string, string)"/> la cookie antiforgery contra el token que llega en
    /// la cabecera HTTP <c>RequestVerificationToken</c> (o <c>__RequestVerificationToken</c>), que DPI-common.js añade a
    /// todas las peticiones AJAX de jQuery, o en el campo de formulario <c>__RequestVerificationToken</c>.
    /// Si falta o no es válido: 403 con un ProjectActionResult en JSON (Success = false) si la petición es AJAX, o un 403
    /// sin cuerpo si no lo es; el detalle solo va a la traza. GET, HEAD, OPTIONS y TRACE no se validan.
    /// Order = 0: se ejecuta después de [Authorize] (Order -1): sin sesión iniciada responde antes [Authorize] (401,
    /// inicio de sesión) y, con ella, este filtro actúa antes que los filtros de acción como [ProyectoActivo].
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public class ValidarAntiForgeryTokenAjaxAttribute : FilterAttribute, IAuthorizationFilter
    {
        public const string MensajeCaducada = "La sesión de seguridad ha caducado. Recargue la página.";
        public const string CampoFormulario = "__RequestVerificationToken";
        public const string Cabecera = "RequestVerificationToken";

        public ValidarAntiForgeryTokenAjaxAttribute()
        {
            Order = 0;
        }

        public void OnAuthorization(AuthorizationContext filterContext)
        {
            if (filterContext == null) throw new ArgumentNullException(nameof(filterContext));
            HttpRequestBase request = filterContext.HttpContext.Request;
            if (!RequiereToken(request.HttpMethod)) return;

            HttpCookie cookie = request.Cookies[AntiForgeryConfig.CookieName];
            string tokenCookie = cookie == null ? null : cookie.Value;
            string tokenPeticion = TokenDeLaPeticion(request);
            try
            {
                if (string.IsNullOrEmpty(tokenCookie) || string.IsNullOrEmpty(tokenPeticion))
                    throw new HttpAntiForgeryException("Falta la cookie o el token antiforgery.");
                ValidarTokens(tokenCookie, tokenPeticion);
            }
            catch (Exception ex)
            {
                // Cualquier fallo de la validación (token ausente, manipulado, de otro usuario o ilegible) rechaza la
                // petición; el detalle no se envía al navegador.
                System.Diagnostics.Trace.TraceWarning("Antiforgery: petición {0} {1} rechazada: {2}",
                    request.HttpMethod, request.RawUrl, ex.Message);
                filterContext.Result = Rechazo(request);
            }
        }

        // Valida la pareja cookie/token para el usuario de la petición (AntiForgery usa HttpContext.Current).
        protected virtual void ValidarTokens(string tokenCookie, string tokenFormulario)
        {
            AntiForgery.Validate(tokenCookie, tokenFormulario);
        }

        private static bool RequiereToken(string metodo)
        {
            return !(string.Equals(metodo, "GET", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(metodo, "HEAD", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(metodo, "OPTIONS", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(metodo, "TRACE", StringComparison.OrdinalIgnoreCase));
        }

        // Cabecera (AJAX: JSON y FormData) y, si no viene, el campo del formulario.
        private static string TokenDeLaPeticion(HttpRequestBase request)
        {
            string token = request.Headers[Cabecera];
            if (string.IsNullOrEmpty(token)) token = request.Headers[CampoFormulario];
            if (string.IsNullOrEmpty(token)) token = request.Form[CampoFormulario];
            return token;
        }

        private static ActionResult Rechazo(HttpRequestBase request)
        {
            if (request.IsAjaxRequest())
            {
                return new ResultadoProhibido
                {
                    Data = new ProjectActionResult
                    {
                        Success = false,
                        ActionType = "error",
                        ActionMessage = MensajeCaducada,
                        ErrorMessage = MensajeCaducada
                    },
                    JsonRequestBehavior = JsonRequestBehavior.AllowGet
                };
            }
            // Texto ASCII en la línea de estado.
            return new HttpStatusCodeResult(HttpStatusCode.Forbidden, "Sesion de seguridad caducada. Recargue la pagina.");
        }

        /// <summary>JSON con código 403 (sin que IIS lo sustituya por su página de error).</summary>
        public class ResultadoProhibido : JsonResult
        {
            public override void ExecuteResult(ControllerContext context)
            {
                if (context == null) throw new ArgumentNullException(nameof(context));
                HttpResponseBase response = context.HttpContext.Response;
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                response.TrySkipIisCustomErrors = true;
                base.ExecuteResult(context);
            }
        }
    }
}
