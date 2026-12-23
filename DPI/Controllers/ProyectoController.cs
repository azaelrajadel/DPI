using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using DPI.DAL.Repositorios;
using DPI.Filters;
using DPI.Models.Clases;
using DPI.Servicios;

namespace DPI.Controllers
{
    /// <summary>
    /// Módulo Proyecto (patrón de DiAlma/Dimodu): listado de los proyectos de la empresa, alta, apertura (proyecto activo
    /// en sesión), datos generales, copia y eliminación. Un proyecto de otra empresa se trata como inexistente: ninguna
    /// acción lo modifica ni revela que existe. El idUsuario sale de la sesión y el idProyecto de la ruta, validado con
    /// Accesible(); nunca se aceptan del formulario.
    /// Todas las acciones POST (incluidas Nuevo y DatosGenerales, cuyo formulario lleva el token) las protege
    /// [ValidarAntiForgeryTokenAjax] (una sola validación: sin [ValidateAntiForgeryToken] en las acciones).
    /// </summary>
    [Authorize]
    [ValidarAntiForgeryTokenAjax]
    public class ProyectoController : Controller
    {
        public const string MensajeNoEncontrado = "El proyecto no existe o no tiene acceso a él";
        public const string MensajeOcupado = "El proyecto tiene un proceso en curso";
        public const string MensajeSinSesion = "La sesión ha caducado. Vuelva a iniciar sesión";

        private const string TituloNuevo = "Nuevo proyecto";
        private const string TituloDatosGenerales = "Datos generales del proyecto";
        private const string TituloAbrir = "Abrir proyecto";
        private const string TituloCopiar = "Copiar proyecto";
        private const string TituloEliminar = "Eliminar proyecto";
        private const string ChildMenu = "proy-child1";

        // ---------- Puntos de extensión (sustituibles en las pruebas, sin tocar la BD Usuarios) ----------

        protected virtual bool PerteneceALaEmpresa(string idPropietario, string idUsuario)
        {
            return UsuariosDeLaEmpresa.Pertenece(idPropietario, idUsuario);
        }

        protected virtual IEnumerable<string> IdsEmpresa(string idUsuario)
        {
            return UsuariosDeLaEmpresa.Ids(idUsuario);
        }

        protected virtual bool Ocupado(int idProyecto)
        {
            return ProyectoOcupado.Hay(idProyecto);
        }

        // Copia los datos del origen en el destino (ya creado y vacío) dentro de la transacción abierta en ctx.
        protected virtual void EjecutarCopia(DPIEntities ctx, int idOrigen, int idDestino)
        {
            ctx.Database.CommandTimeout = 300;
            ctx.Database.ExecuteSqlCommand("EXEC dbo.sp_CopiarProyecto @p0, @p1", idOrigen, idDestino);
        }

        // ---------- Acciones ----------

        // GET: Proyecto — proyectos de todos los usuarios de la empresa, el más reciente primero.
        public ActionResult Index()
        {
            ViewBag.childMenu = ChildMenu;
            string idUsuario = IdUsuario();
            var ids = string.IsNullOrEmpty(idUsuario) ? new List<string>() : IdsEmpresa(idUsuario).ToList();
            using (var ctx = new DPIEntities())
            {
                var proyectos = ctx.Proyecto.AsNoTracking()
                    .Where(p => ids.Contains(p.idUsuario))
                    .OrderByDescending(p => p.fecha)
                    .ToList();
                return View(proyectos);
            }
        }

        // GET: Proyecto/Nuevo — formulario con los valores por defecto (Proyecto 1, Cliente 1, ...); el alta ocurre en el POST.
        public ActionResult Nuevo()
        {
            ViewBag.childMenu = ChildMenu;
            ViewBag.esNuevo = true;
            return View("DatosGenerales", Proyecto.NuevoConValoresPorDefecto());
        }

        // POST: Proyecto/Nuevo — crea el proyecto del usuario de la sesión junto con su fila de Parametros (en una sola
        // transacción) y lo deja abierto.
        [HttpPost]
        public ActionResult Nuevo([Bind(Include = "nombre,cliente,elaborado,aprobado")] Proyecto p)
        {
            string idUsuario = IdUsuario();
            if (string.IsNullOrEmpty(idUsuario))
                return Error(TituloNuevo, MensajeSinSesion);
            if (!ModelState.IsValid)
                return ErroresValidacion(TituloNuevo);

            var nuevo = new Proyecto
            {
                nombre = p.nombre,
                cliente = p.cliente,
                elaborado = p.elaborado,
                aprobado = p.aprobado,
                fecha = DateTime.Now,
                idUsuario = idUsuario
            };
            using (var ctx = new DPIEntities())
            using (var tx = ctx.Database.BeginTransaction())
            {
                ctx.Proyecto.Add(nuevo);
                ctx.SaveChanges();
                ctx.Parametros.Add(ParametrosPorDefecto.Crear(nuevo.idProyecto));
                ctx.SaveChanges();
                tx.Commit();
            }

            ProyectoSesion.Abrir(Session, nuevo, 1);
            return Exito(TituloNuevo, "Se ha creado y abierto el proyecto.");
        }

        // POST: Proyecto/Cargar/5 — abre el proyecto (proyecto activo en sesión) con el nivel de menú que le corresponde.
        [HttpPost]
        public JsonResult Cargar(int id)
        {
            var proyecto = Accesible(id);
            if (proyecto == null)
                return NoEncontrado(TituloAbrir);

            int opMenu;
            using (var db = new UnidadTrabajoDPI(proyecto.idProyecto))
                opMenu = MenuProyecto.Calcular(db);
            ProyectoSesion.Abrir(Session, proyecto, opMenu);
            return Exito(TituloAbrir, "Se ha abierto el proyecto.");
        }

        // GET: Proyecto/DatosGenerales/5 (sin id: el proyecto activo).
        public ActionResult DatosGenerales(int? id)
        {
            ViewBag.childMenu = ChildMenu;
            int? idProyecto = id ?? ProyectoSesion.IdProyecto(Session);
            if (!idProyecto.HasValue)
                return RedirectToAction("Index");

            var proyecto = Accesible(idProyecto.Value);
            if (proyecto == null)
                return HttpNotFound();

            ViewBag.esNuevo = false;
            return View(proyecto);
        }

        // POST: Proyecto/DatosGenerales/5 — actualiza solo nombre, cliente, elaborado y aprobado del proyecto de la ruta.
        [HttpPost]
        public ActionResult DatosGenerales(int? id, [Bind(Include = "nombre,cliente,elaborado,aprobado")] Proyecto p)
        {
            var proyecto = id.HasValue ? Accesible(id.Value) : null;
            if (proyecto == null)
                return NoEncontrado(TituloDatosGenerales);
            if (!ModelState.IsValid)
                return ErroresValidacion(TituloDatosGenerales);

            using (var ctx = new DPIEntities())
            {
                var fila = ctx.Proyecto.Find(proyecto.idProyecto);
                if (fila == null)
                    return NoEncontrado(TituloDatosGenerales);
                fila.nombre = p.nombre;
                fila.cliente = p.cliente;
                fila.elaborado = p.elaborado;
                fila.aprobado = p.aprobado;
                // Todo proyecto debe tener su fila de Parametros (la necesitan los procesos y sp_IndicadoresTop20).
                if (!ctx.Parametros.Any(x => x.idProyecto == fila.idProyecto))
                    ctx.Parametros.Add(ParametrosPorDefecto.Crear(fila.idProyecto));
                ctx.SaveChanges();

                if (ProyectoSesion.IdProyecto(Session) == fila.idProyecto)
                    Session["proyecto"] = fila.nombre;
            }
            return Exito(TituloDatosGenerales, "Se han guardado los datos generales del proyecto.");
        }

        // POST: Proyecto/Copiar/5 — nuevo proyecto del usuario actual con todos los datos del origen; la fila Proyecto,
        // sus Parametros y la copia (sp_CopiarProyecto) van en una única transacción: si algo falla no queda nada.
        [HttpPost]
        public JsonResult Copiar(int id)
        {
            var origen = Accesible(id);
            if (origen == null)
                return NoEncontrado(TituloCopiar);
            if (Ocupado(origen.idProyecto))
                return Error(TituloCopiar, MensajeOcupado);

            string nombre = origen.nombre + "_copia";
            if (nombre.Length > 50)
                nombre = nombre.Substring(0, 50);

            var copia = new Proyecto
            {
                nombre = nombre,
                cliente = origen.cliente,
                elaborado = origen.elaborado,
                aprobado = origen.aprobado,
                fecha = DateTime.Now,
                idUsuario = IdUsuario(),
                // La copia lleva también los datos calculados del origen: conserva si su actualización estaba completa.
                actualizacionCompleta = origen.actualizacionCompleta
            };
            try
            {
                using (var ctx = new DPIEntities())
                using (var tx = ctx.Database.BeginTransaction())
                {
                    ctx.Proyecto.Add(copia);
                    ctx.SaveChanges();
                    // Parametros por defecto; sp_CopiarProyecto los sustituye por los del origen si este los tiene.
                    ctx.Parametros.Add(ParametrosPorDefecto.Crear(copia.idProyecto));
                    ctx.SaveChanges();
                    EjecutarCopia(ctx, origen.idProyecto, copia.idProyecto);
                    tx.Commit();
                }
            }
            catch (Exception ex)
            {
                // La transacción no confirmada se deshace al salir del using: no queda el proyecto destino.
                Trace.TraceError("ProyectoController.Copiar: error al copiar el proyecto {0}: {1}", origen.idProyecto, ex);
                return Error(TituloCopiar, "No se ha podido copiar el proyecto. No se ha creado ninguna copia.");
            }

            // El mensaje se pinta como HTML en el navegador (formSubmit): el nombre, dato de usuario, va codificado.
            var r = Exito(TituloCopiar, "Se ha creado el proyecto " + HttpUtility.HtmlEncode(copia.nombre) + ".");
            ((ProjectActionResult)r.Data).Data = new { idProyecto = copia.idProyecto };
            return r;
        }

        // POST: Proyecto/Eliminar/5 — borra el proyecto y todos sus datos; si era el activo, lo cierra en la sesión.
        [HttpPost]
        public JsonResult Eliminar(int id)
        {
            var proyecto = Accesible(id);
            if (proyecto == null)
                return NoEncontrado(TituloEliminar);
            if (Ocupado(proyecto.idProyecto))
                return Error(TituloEliminar, MensajeOcupado);

            using (var ctx = new DPIEntities())
            {
                ctx.Database.CommandTimeout = 300;
                ctx.Database.ExecuteSqlCommand("EXEC dbo.sp_EliminarProyecto @p0", proyecto.idProyecto);
            }
            // Sin proceso en curso (comprobado arriba): se descartan las instancias en memoria del proyecto borrado
            // (estado/resultado del último proceso) y su plaza de optimización, si quedara alguna.
            GeneticAlgorithmService.Quitar(proyecto.idProyecto);
            IS_Articulo.Quitar(proyecto.idProyecto);
            IS_RowData.Quitar(proyecto.idProyecto);
            LimiteOptimizaciones.Liberar(proyecto.idProyecto);

            if (ProyectoSesion.IdProyecto(Session) == proyecto.idProyecto)
                ProyectoSesion.Cerrar(Session);
            return Exito(TituloEliminar, "Se ha eliminado el proyecto.");
        }

        // ---------- Auxiliares ----------

        // Usuario de la sesión (lo pone el login); si la sesión se ha perdido pero la autenticación sigue, se recupera.
        private string IdUsuario()
        {
            return ProyectoSesion.IdUsuario(Session, User);
        }

        // El proyecto, si existe y es de la empresa del usuario; si no, null (se responde como "no encontrado").
        protected Proyecto Accesible(int id)
        {
            string idUsuario = IdUsuario();
            if (string.IsNullOrEmpty(idUsuario))
                return null;
            Proyecto proyecto;
            using (var ctx = new DPIEntities())
                proyecto = ctx.Proyecto.AsNoTracking().FirstOrDefault(p => p.idProyecto == id);
            if (proyecto == null || !PerteneceALaEmpresa(proyecto.idUsuario, idUsuario))
                return null;
            return proyecto;
        }

        private JsonResult Exito(string titulo, string mensaje)
        {
            return Json(new ProjectActionResult
            {
                ActionName = titulo,
                ActionType = "info",
                ActionMessage = mensaje,
                Success = true
            }, JsonRequestBehavior.AllowGet);
        }

        private JsonResult Error(string titulo, string mensaje)
        {
            return Json(new ProjectActionResult
            {
                ActionName = titulo,
                ActionType = "error",
                ErrorMessage = mensaje,
                Success = false
            }, JsonRequestBehavior.AllowGet);
        }

        private JsonResult NoEncontrado(string titulo)
        {
            return Error(titulo, MensajeNoEncontrado);
        }

        private JsonResult ErroresValidacion(string titulo)
        {
            return Json(new ProjectActionResult
            {
                ActionName = titulo,
                ActionType = "error",
                ErrorMessage = "Existen errores en los datos introducidos.",
                Success = false,
                HasValidationErrors = true,
                Errors = ModelState
                    .Where(ms => ms.Value.Errors.Any())
                    .Select(ms => new KeyValuePair<string, string[]>(ms.Key, ms.Value.Errors.Select(e => e.ErrorMessage).ToArray()))
                    .ToList()
            }, JsonRequestBehavior.AllowGet);
        }
    }
}
