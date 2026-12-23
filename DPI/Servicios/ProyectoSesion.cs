using System.Security.Principal;
using System.Web;
using Microsoft.AspNet.Identity;

namespace DPI.Servicios
{
    // Proyecto activo guardado en la sesión (patrón Dimensia): Session["idProyecto"|"proyecto"|"opMenu"|"idUsuario"].
    // El idProyecto de trabajo sale siempre de aquí (validado por [ProyectoActivo]), nunca de un parámetro del cliente.
    public static class ProyectoSesion
    {
        // Id del proyecto abierto, o null si no hay (o la sesión está deshabilitada).
        public static int? IdProyecto(HttpSessionStateBase s)
        {
            var v = s?["idProyecto"];
            if (v is int id && id > 0) return id;
            return null;
        }

        public static string IdUsuario(HttpSessionStateBase s)
        {
            return s?["idUsuario"] as string;
        }

        // Usuario de la sesión (lo pone el login). Si hay un usuario autenticado (principal) manda éste: cuando la sesión
        // ASP.NET ha caducado ("recordarme") o guarda otro usuario distinto, se devuelve el del principal y se vuelve a
        // guardar en la sesión solo si es escribible. Un principal NO autenticado nunca se usa: sin él se mantiene el
        // valor de la sesión (o null si no hay). Los controladores están bajo [Authorize], así que no llegan sin autenticar.
        public static string IdUsuario(HttpSessionStateBase s, IPrincipal usuario)
        {
            string id = IdUsuario(s);
            if (usuario?.Identity != null && usuario.Identity.IsAuthenticated)
            {
                string delPrincipal = usuario.Identity.GetUserId();
                if (!string.IsNullOrEmpty(delPrincipal) && delPrincipal != id)
                {
                    id = delPrincipal;
                    if (Escribible(s))
                        s["idUsuario"] = id;
                }
            }
            return string.IsNullOrEmpty(id) ? null : id;
        }

        // false si no hay sesión o es de solo lectura ([SessionState(ReadOnly)], p. ej. WarehouseController).
        public static bool Escribible(HttpSessionStateBase s)
        {
            return s != null && !s.IsReadOnly;
        }

        public static void Abrir(HttpSessionStateBase s, Proyecto p, int opMenu)
        {
            s["idProyecto"] = p.idProyecto;
            s["proyecto"] = p.nombre;
            s["opMenu"] = opMenu;
        }

        // Cierra el proyecto activo; el usuario sigue con su sesión iniciada (idUsuario no se toca).
        public static void Cerrar(HttpSessionStateBase s)
        {
            if (s == null) return;
            s["idProyecto"] = null;
            s["proyecto"] = null;
            s["opMenu"] = 0;
        }
    }
}
