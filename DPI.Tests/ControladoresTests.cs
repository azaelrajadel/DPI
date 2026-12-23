using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Security.Principal;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using DPI.Filters;
using DPI.Models.Clases;
using DPI.Servicios;
using DPI.ViewModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Tarea 9: controladores existentes adaptados al proyecto activo ([ProyectoActivo], menu por peticion, usuario
    // recuperado de la autenticacion, Parametros del proyecto de sesion, vistas q* acotadas,
    // limpieza de procesos al eliminar). Las de BD crean proyectos "__test_t9__" y los borran en finally.
    [TestClass]
    public class ControladoresTests
    {
        private const string Prefijo = "__test_t9__";
        private const string Yo = "u-test-t9";

        // ---------- Utilidades de BD ----------

        private static int CrearProyecto(bool conParametros = true)
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = Prefijo, cliente = "test", fecha = DateTime.Now, idUsuario = Yo };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
                if (conParametros)
                {
                    ctx.Parametros.Add(ParametrosPorDefecto.Crear(p.idProyecto));
                    ctx.SaveChanges();
                }
                return p.idProyecto;
            }
        }

        private static void EliminarProyecto(int idProyecto)
        {
            using (var ctx = new DPIEntities())
                ctx.Database.ExecuteSqlCommand("EXEC dbo.sp_EliminarProyecto @p0", idProyecto);
        }

        private static int CrearArticulo(int idProyecto, string codigo, int ubicacion = 0)
        {
            using (var ctx = new DPIEntities())
            {
                var a = new Articulo { idProyecto = idProyecto, codigo = codigo, descripcion = "prueba " + codigo, peso = 1, ventas = 1, ordenes = 1, ubicacion = ubicacion };
                ctx.Articulo.Add(a);
                ctx.SaveChanges();
                return a.id;
            }
        }

        private static void CrearIncidencia(int idProyecto, int a, int b, int cantidad = 1)
        {
            using (var ctx = new DPIEntities())
            {
                ctx.CalcIncidenciaConjunta.Add(new CalcIncidenciaConjunta { idProyecto = idProyecto, idArticuloA = a, idArticuloB = b, cantidad = cantidad });
                // Como tras una actualizacion completa (el menu exige el marcador ademas de las relaciones).
                ctx.Proyecto.Find(idProyecto).actualizacionCompleta = true;
                ctx.SaveChanges();
            }
        }

        private static Parametros LeerParametros(int id)
        {
            using (var ctx = new DPIEntities())
                return ctx.Parametros.AsNoTracking().FirstOrDefault(p => p.idProyecto == id);
        }

        private static SesionFalsa SesionDe(int idProyecto)
        {
            var s = new SesionFalsa();
            s["idUsuario"] = Yo;
            ProyectoSesion.Abrir(s, new Proyecto { idProyecto = idProyecto, nombre = Prefijo }, 1);
            return s;
        }

        private static T Controlador<T>(T c, HttpContextFalso http) where T : Controller
        {
            c.ControllerContext = new ControllerContext(http, new RouteData(), c);
            return c;
        }

        private static ActionExecutingContext Contexto(HttpContextFalso http)
        {
            return new ActionExecutingContext { HttpContext = http, Controller = new ControladorFalso() };
        }

        private static IPrincipal Autenticado(string idUsuario)
        {
            var identidad = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, idUsuario) }, "Prueba");
            return new ClaimsPrincipal(identidad);
        }

        // ---------- A. Atributos de los controladores ----------

        [TestMethod]
        public void Controladores_DeDatos_TienenProyectoActivoYAuthorize()
        {
            foreach (var t in new[] { typeof(ArticuloController), typeof(RowDataController), typeof(WarehouseController), typeof(ParametrosController) })
            {
                Assert.IsTrue(t.GetCustomAttributes(typeof(ProyectoActivoAttribute), true).Any(), t.Name + " sin [ProyectoActivo]");
                Assert.IsTrue(t.GetCustomAttributes(typeof(AuthorizeAttribute), true).Any(), t.Name + " sin [Authorize]");
            }
            Assert.IsTrue(typeof(DPIController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Any());
            Assert.IsFalse(typeof(DPIController).GetCustomAttributes(typeof(ProyectoActivoAttribute), true).Any(),
                "la pantalla de inicio no exige proyecto");
        }

        // ---------- B. Nivel de menu refrescado en cada peticion ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_PoneOpMenuEnItemsYEnSesion_SegunLosCalculadosDelProyecto()
        {
            int p = CrearProyecto();
            try
            {
                int a = CrearArticulo(p, "A1", ubicacion: 5);
                int b = CrearArticulo(p, "A2");
                var s = SesionDe(p);
                s["opMenu"] = 0;   // desfasado
                var http = new HttpContextFalso(s);

                var ctx = Contexto(http);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                Assert.IsNull(ctx.Result);
                Assert.AreEqual(1, http.Items["opMenu"]);
                Assert.AreEqual(1, s["opMenu"]);

                CrearIncidencia(p, a, b);
                http = new HttpContextFalso(s);
                ctx = Contexto(http);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                Assert.IsNull(ctx.Result);
                Assert.AreEqual(3, http.Items["opMenu"]);
                Assert.AreEqual(3, s["opMenu"]);
            }
            finally { EliminarProyecto(p); }
        }

        // Warehouse tiene sesion de solo lectura: el nivel va por Items y la sesion no se escribe (ni se lanza).
        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_SesionDeSoloLectura_PoneItemsYNoEscribeLaSesion()
        {
            int p = CrearProyecto();
            try
            {
                int a = CrearArticulo(p, "A1");
                int b = CrearArticulo(p, "A2");
                CrearIncidencia(p, a, b);
                var s = SesionDe(p);
                s.SoloLectura = true;
                var http = new HttpContextFalso(s);
                var ctx = Contexto(http);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                Assert.IsNull(ctx.Result);
                Assert.AreEqual(2, http.Items["opMenu"]);
                Assert.AreEqual(1, s["opMenu"], "no debe escribir en una sesion de solo lectura");
            }
            finally { EliminarProyecto(p); }
        }

        // ---------- C. Usuario recuperado de la autenticacion ("recordarme" con sesion caducada) ----------

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SinSesion_UsaElPrincipalYLoGuarda()
        {
            var s = new SesionFalsa();
            Assert.AreEqual("u-principal", ProyectoSesion.IdUsuario(s, Autenticado("u-principal")));
            Assert.AreEqual("u-principal", s["idUsuario"]);
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SesionYPrincipalCoinciden_Sesion()
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "u-1";
            Assert.AreEqual("u-1", ProyectoSesion.IdUsuario(s, Autenticado("u-1")));
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SesionDistintaDelPrincipal_PrefiereElPrincipalYLoReGuarda()
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "A";
            Assert.AreEqual("B", ProyectoSesion.IdUsuario(s, Autenticado("B")));
            Assert.AreEqual("B", s["idUsuario"]);
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SesionDistintaDelPrincipal_SoloLectura_DevuelveElPrincipalSinEscribir()
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "A";
            s.SoloLectura = true;
            Assert.AreEqual("B", ProyectoSesion.IdUsuario(s, Autenticado("B")));
            Assert.AreEqual("A", s["idUsuario"]);
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_PrincipalNoAutenticado_NuncaLoUsa()
        {
            var anonimo = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "B") }));
            var s = new SesionFalsa();
            Assert.IsNull(ProyectoSesion.IdUsuario(s, anonimo));
            Assert.IsNull(s["idUsuario"]);
            s["idUsuario"] = "A";
            Assert.AreEqual("A", ProyectoSesion.IdUsuario(s, anonimo));
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SesionDeSoloLectura_NoLaEscribe()
        {
            var s = new SesionFalsa { SoloLectura = true };
            Assert.AreEqual("u-principal", ProyectoSesion.IdUsuario(s, Autenticado("u-principal")));
            Assert.IsNull(s["idUsuario"]);
        }

        [TestMethod]
        public void ProyectoSesion_IdUsuario_SinAutenticar_Null()
        {
            var anonimo = new ClaimsPrincipal(new ClaimsIdentity());
            Assert.IsNull(ProyectoSesion.IdUsuario(new SesionFalsa(), anonimo));
            Assert.IsNull(ProyectoSesion.IdUsuario(new SesionFalsa(), null));
            Assert.IsNull(ProyectoSesion.IdUsuario(null, null));
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_SesionSinIdUsuario_ConPrincipalAutenticado_DejaPasar()
        {
            int p = CrearProyecto();
            try
            {
                var s = new SesionFalsa();
                s["idProyecto"] = p;
                var http = new HttpContextFalso(s) { User = Autenticado(Yo) };
                var ctx = Contexto(http);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                Assert.IsNull(ctx.Result, "con la autenticacion vigente no debe rechazar");
                Assert.AreEqual(p, s["idProyecto"]);
                Assert.AreEqual(Yo, s["idUsuario"]);
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void ProyectoController_SesionSinIdUsuario_ConPrincipalAutenticado_Carga()
        {
            int p = CrearProyecto();
            try
            {
                var s = new SesionFalsa();
                var c = Controlador(new ProyectoController(), new HttpContextFalso(s) { User = Autenticado(Yo) });
                var r = (ProjectActionResult)((JsonResult)c.Cargar(p)).Data;
                Assert.IsTrue(r.Success, r.ErrorMessage);
                Assert.AreEqual(p, s["idProyecto"]);
            }
            finally { EliminarProyecto(p); }
        }

        // ---------- D. Parametros: siempre los del proyecto de sesion ----------

        private static Parametros Posteado(int idProyectoDelFormulario)
        {
            var f = ParametrosPorDefecto.Crear(idProyectoDelFormulario);
            f.porVentas = 0.30m;
            f.porPedidos = 0.70m;
            f.porPeso = 0.00m;
            f.porCoincidencia = 99.50m;
            f.nroSimulaciones = 5000;
            f.nroIndividuos = 7;
            f.porAlmacen = 90.00m;
            f.corrVentas = 11;
            f.corrRelaciones = 12;
            f.incluirSolInicial = false;
            return f;
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Parametros_Guardar_ConIdProyectoAjeno_ActualizaElActivoYNoElOtro()
        {
            int activo = CrearProyecto(), otro = CrearProyecto();
            try
            {
                int a = CrearArticulo(activo, "A1");
                int b = CrearArticulo(activo, "A2");
                CrearIncidencia(activo, a, b, 4);
                var c = Controlador(new ParametrosController(), new HttpContextFalso(SesionDe(activo)));

                var r = (ProjectActionResult)((JsonResult)c.Guardar(Posteado(otro))).Data;
                Assert.IsTrue(r.Success, r.ErrorMessage);

                var act = LeerParametros(activo);
                Assert.AreEqual(0.30m, act.porVentas);
                Assert.AreEqual(0.70m, act.porPedidos);
                Assert.AreEqual(99.50m, act.porCoincidencia);
                Assert.AreEqual(5000, act.nroSimulaciones);
                Assert.AreEqual(7, act.nroIndividuos);
                Assert.AreEqual(90.00m, act.porAlmacen);
                Assert.AreEqual(11, act.corrVentas);
                Assert.AreEqual(12, act.corrRelaciones);
                Assert.IsFalse(act.incluirSolInicial);
                Assert.AreEqual(4, act.valorRelFuerte, "valorRelFuerte lo recalcula el analizador");

                var intacto = LeerParametros(otro);
                Assert.AreEqual(1000, intacto.nroIndividuos);
                Assert.AreEqual(0.40m, intacto.porVentas);
                Assert.AreEqual(30, intacto.corrVentas);
            }
            finally { EliminarProyecto(activo); EliminarProyecto(otro); }
        }

        // Proyecto recien creado (nivel 1, sin calculados) y sin fila de Parametros: Guardar la crea y no falla.
        [TestMethod]
        [TestCategory("BD")]
        public void Parametros_Guardar_SinFilaNiDatos_CreaLaFilaDelActivo()
        {
            int activo = CrearProyecto(conParametros: false);
            try
            {
                var c = Controlador(new ParametrosController(), new HttpContextFalso(SesionDe(activo)));
                var r = (ProjectActionResult)((JsonResult)c.Guardar(Posteado(0))).Data;
                Assert.IsTrue(r.Success, r.ErrorMessage);
                var fila = LeerParametros(activo);
                Assert.IsNotNull(fila);
                Assert.AreEqual(7, fila.nroIndividuos);
            }
            finally { EliminarProyecto(activo); }
        }

        // ---------- E. Vistas q* sin TOP: Take en el controlador ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Articulo_Index_Muestra12OrdenadosPorId()
        {
            int p = CrearProyecto();
            try
            {
                var ids = Enumerable.Range(1, 13).Select(i => CrearArticulo(p, "C" + i)).ToList();
                var c = Controlador(new ArticuloController(), new HttpContextFalso(SesionDe(p)));
                var modelo = (vArticulo)((ViewResult)c.Index()).Model;
                Assert.AreEqual(13, modelo.cantidadTotal);
                CollectionAssert.AreEqual(ids.Take(12).ToList(), modelo.data.Select(x => x.id).ToList());
            }
            finally { EliminarProyecto(p); }
        }

        // ---------- G. Indicadores libera su unidad de trabajo ----------

        [TestMethod]
        public void Indicadores_EsDesechable()
        {
            Assert.IsTrue(typeof(IDisposable).IsAssignableFrom(typeof(Indicadores)));
        }

        // ---------- H. Eliminar quita los procesos en memoria del proyecto ----------

        [TestMethod]
        [TestCategory("BD")]
        public void ProyectoController_Eliminar_QuitaLosProcesosYLaPlaza()
        {
            int p = CrearProyecto();
            try
            {
                var ga = GeneticAlgorithmService.Para(p);
                var ia = IS_Articulo.Para(p);
                var ir = IS_RowData.Para(p);
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(p));

                var s = SesionDe(p);
                var c = Controlador(new ProyectoController(), new HttpContextFalso(s));
                var r = (ProjectActionResult)((JsonResult)c.Eliminar(p)).Data;
                Assert.IsTrue(r.Success, r.ErrorMessage);

                Assert.AreNotSame(ga, GeneticAlgorithmService.Para(p));
                Assert.AreNotSame(ia, IS_Articulo.Para(p));
                Assert.AreNotSame(ir, IS_RowData.Para(p));
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(p), "la plaza del proyecto eliminado debe quedar libre");
            }
            finally
            {
                LimiteOptimizaciones.Liberar(p);
                EliminarProyecto(p);
            }
        }

        // ---------- I. Control y sondeo de la optimizacion atados al proceso del proyecto activo ----------
        // Proyectos ficticios (sin filas en BD): GeneticAlgorithmService.Para crea instancias en memoria.

        private const int ProyA = 1999990001, ProyB = 1999990002;
        private const string MensajeAjeno = "El proceso pertenece a otro proyecto o ya no existe. Recargue la pagina.";

        // Proceso en curso que solo termina al cancelarlo (no usa la BD).
        private static string Arrancar(GeneticAlgorithmService s)
        {
            string id = s.StartProcess(ct => ct.WaitHandle.WaitOne());
            Assert.IsNotNull(id);
            for (int i = 0; i < 200 && s.GetOptimizationStatus().Status != "En progreso"; i++) System.Threading.Thread.Sleep(10);
            Assert.AreEqual("En progreso", s.GetOptimizationStatus().Status);
            return id;
        }

        private static void Parar(int idProyecto, string id)
        {
            var s = GeneticAlgorithmService.Para(idProyecto);
            try { if (s.EnCurso) s.DetenerEjecucion(id); }
            finally { GeneticAlgorithmService.Quitar(idProyecto); }
        }

        private static object Valor(ActionResult r, string propiedad)
        {
            var datos = ((JsonResult)r).Data;
            var p = datos.GetType().GetProperty(propiedad);
            return p == null ? null : p.GetValue(datos);
        }

        private static void AssertAjeno(ActionResult r)
        {
            Assert.AreEqual(false, Valor(r, "success"));
            Assert.AreEqual(MensajeAjeno, Valor(r, "message"));
        }

        // Pestaña A con la optimizacion de A; la sesion tiene ya el proyecto B (otra pestaña): nada de A afecta a B.
        [TestMethod]
        public void Warehouse_IdDeOtroProyecto_StatusPauseResumeDetener_RespondenAjenoSinTocarProcesos()
        {
            var sa = GeneticAlgorithmService.Para(ProyA);
            var sb = GeneticAlgorithmService.Para(ProyB);
            string idA = null, idB = null;
            try
            {
                idA = Arrancar(sa);
                idB = Arrancar(sb);
                var c = Controlador(new WarehouseController(), new HttpContextFalso(SesionDe(ProyB)));

                AssertAjeno(c.OptimizationStatus(idA));
                AssertAjeno(c.PauseOptimization(idA));
                Assert.IsFalse(sb.GetOptimizationStatus().IsPaused, "no debe pausar el proceso del proyecto activo");
                Assert.AreEqual("En progreso", sb.GetOptimizationStatus().Status);

                sb.GetOptimizationStatus().IsPaused = true;   // B en pausa: reanudar con el id de A no lo toca
                AssertAjeno(c.ResumeOptimization(idA));
                Assert.IsTrue(sb.GetOptimizationStatus().IsPaused);
                Assert.AreEqual("En progreso", sb.GetOptimizationStatus().Status);
                sb.GetOptimizationStatus().IsPaused = false;

                AssertAjeno(c.DetenerOptimizacion(idA));
                Assert.IsTrue(sb.EnCurso, "no debe detener el proceso del proyecto activo");
                Assert.IsTrue(sa.EnCurso);
                Assert.IsFalse(sa.GetOptimizationStatus().IsPaused);
                Assert.AreEqual("En progreso", sa.GetOptimizationStatus().Status);

                // Sin id (o vacio) Pause/Resume tampoco actuan a ciegas.
                AssertAjeno(c.PauseOptimization(null));
                AssertAjeno(c.ResumeOptimization(""));
                Assert.IsFalse(sb.GetOptimizationStatus().IsPaused);
            }
            finally { Parar(ProyA, idA); Parar(ProyB, idB); }
        }

        [TestMethod]
        public void Warehouse_Status_SinProcesoEnCurso_ConIdAntiguo_RespondeAjeno()
        {
            try
            {
                GeneticAlgorithmService.Para(ProyB);
                var c = Controlador(new WarehouseController(), new HttpContextFalso(SesionDe(ProyB)));
                AssertAjeno(c.OptimizationStatus("id-que-ya-no-existe"));
                AssertAjeno(c.PauseOptimization("id-que-ya-no-existe"));
            }
            finally { GeneticAlgorithmService.Quitar(ProyB); }
        }

        // Sin id (carga de Ubicar): el estado del proyecto activo, con el id del proceso para retomar el sondeo.
        [TestMethod]
        public void Warehouse_Status_SinId_DevuelveElProcesoDelProyectoActivoConSuId()
        {
            var sb = GeneticAlgorithmService.Para(ProyB);
            string idB = null;
            try
            {
                var c = Controlador(new WarehouseController(), new HttpContextFalso(SesionDe(ProyB)));
                Assert.AreEqual("No iniciado", Valor(c.OptimizationStatus(null), "status"));

                idB = Arrancar(sb);
                sb.GetOptimizationStatus().MaxGlobalValues = new List<string>();
                var r = c.OptimizationStatus(null);
                Assert.AreEqual("En progreso", Valor(r, "status"));
                Assert.AreEqual(idB, Valor(r, "id"));
            }
            finally { Parar(ProyB, idB); }
        }

        [TestMethod]
        public void Warehouse_StatusResumeDetener_ConElIdCorrecto_Funcionan()
        {
            var sb = GeneticAlgorithmService.Para(ProyB);
            string idB = null;
            try
            {
                idB = Arrancar(sb);
                sb.GetOptimizationStatus().MaxGlobalValues = new List<string>();
                var c = Controlador(new WarehouseController(), new HttpContextFalso(SesionDe(ProyB)));

                var st = c.OptimizationStatus(idB);
                Assert.AreEqual("En progreso", Valor(st, "status"));
                Assert.AreEqual(idB, Valor(st, "id"));

                sb.GetOptimizationStatus().IsPaused = true;
                Assert.AreEqual(true, Valor(c.ResumeOptimization(idB), "success"));
                Assert.IsFalse(sb.GetOptimizationStatus().IsPaused);
                Assert.AreEqual("Reanudado", sb.GetOptimizationStatus().Status);

                Assert.AreEqual(true, Valor(c.DetenerOptimizacion(idB), "success"));
                Assert.IsFalse(sb.EnCurso);
            }
            finally { Parar(ProyB, idB); }
        }

        // Pausar guarda la solucion intermedia en BD (proyecto ficticio: sin filas que tocar).
        [TestMethod]
        [TestCategory("BD")]
        public void Warehouse_Pause_ConElIdCorrecto_PausaElProceso()
        {
            var sb = GeneticAlgorithmService.Para(ProyB);
            string idB = null;
            try
            {
                idB = Arrancar(sb);
                sb.GetOptimizationStatus().MaxGlobalIDs = new List<int>();
                var c = Controlador(new WarehouseController(), new HttpContextFalso(SesionDe(ProyB)));

                var r = c.PauseOptimization(idB);
                Assert.AreEqual(true, Valor(r, "success"), (string)Valor(r, "message"));
                Assert.IsTrue(sb.GetOptimizationStatus().IsPaused);
                Assert.AreEqual("Pausado", sb.GetOptimizationStatus().Status);
            }
            finally { Parar(ProyB, idB); }
        }

        // ---------- Dobles hechos a mano ----------

        private class SesionFalsa : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> valores = new Dictionary<string, object>();
            public bool SoloLectura { get; set; }
            public override bool IsReadOnly { get { return SoloLectura; } }
            public override object this[string name]
            {
                get { object v; return valores.TryGetValue(name, out v) ? v : null; }
                set { valores[name] = value; }
            }
        }

        private class PeticionFalsa : HttpRequestBase
        {
            private readonly NameValueCollection cabeceras = new NameValueCollection();
            public override NameValueCollection Headers { get { return cabeceras; } }
            public override string this[string key] { get { return cabeceras[key]; } }
        }

        private class HttpContextFalso : HttpContextBase
        {
            private readonly HttpSessionStateBase sesion;
            private readonly HttpRequestBase peticion = new PeticionFalsa();
            private readonly IDictionary items = new Hashtable();
            public HttpContextFalso(HttpSessionStateBase s) { sesion = s; }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override IDictionary Items { get { return items; } }
            public override IPrincipal User { get; set; }
        }

        private class ControladorFalso : Controller { }
    }
}
