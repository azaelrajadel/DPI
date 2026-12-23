using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using DPI.Controllers;
using DPI.DAL.Repositorios;
using DPI.Filters;
using DPI.Servicios;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Pruebas de la DAL por proyecto, de la sesion de proyecto y del filtro [ProyectoActivo].
    // Las de BD crean proyectos de prueba (nombre "__test_t6__") y los borran con sp_EliminarProyecto en finally.
    [TestClass]
    public class DalTests
    {
        private const string Prefijo = "__test_t6__";

        private static int CrearProyecto(string idUsuario = "u-test-t6")
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = Prefijo, cliente = "test", fecha = DateTime.Now, idUsuario = idUsuario };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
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
                var a = new Articulo { idProyecto = idProyecto, codigo = codigo, descripcion = "prueba", peso = 1, ventas = 1, ordenes = 1, ubicacion = ubicacion };
                ctx.Articulo.Add(a);
                ctx.SaveChanges();
                return a.id;
            }
        }

        // ---------- UnidadTrabajoDPI / RepositorioGenerico ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Get_SoloDevuelveLosDelProyecto()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                CrearArticulo(p1, "A1");
                CrearArticulo(p2, "B1");
                CrearArticulo(p2, "B2");
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    Assert.AreEqual(p1, db.IdProyecto);
                    var arts = db.ArticuloRepository.Get().ToList();
                    Assert.AreEqual(1, arts.Count);
                    Assert.AreEqual("A1", arts[0].codigo);
                    Assert.AreEqual(1, db.ArticuloRepository.Get(a => a.codigo.StartsWith("B") || a.codigo == "A1").Count());
                    Assert.AreEqual(1, db.ArticuloRepository.Consulta().Count());
                    // Las vistas tambien se filtran.
                    Assert.AreEqual(1, db.qArticuloRepository.Get().Count());
                }
                using (var db = new UnidadTrabajoDPI(p2))
                    Assert.AreEqual(2, db.ArticuloRepository.Get().Count());
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Insert_SinIdProyecto_SaveLoSella()
        {
            int p1 = CrearProyecto();
            try
            {
                int id;
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    var a = new Articulo { codigo = "N1", descripcion = "nuevo", peso = 1, ventas = 1, ordenes = 1, ubicacion = 0 };
                    db.ArticuloRepository.Insert(a);
                    db.Save();
                    id = a.id;
                }
                using (var ctx = new DPIEntities())
                    Assert.AreEqual(p1, ctx.Articulo.AsNoTracking().Single(x => x.id == id).idProyecto);
            }
            finally { EliminarProyecto(p1); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Existe_YGetByID_DeOtroProyecto_NoLoVe()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int deP1 = CrearArticulo(p1, "A1");
                int deP2 = CrearArticulo(p2, "B1");
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    Assert.IsTrue(db.ArticuloRepository.Existe(deP1));
                    Assert.IsFalse(db.ArticuloRepository.Existe(deP2));
                    Assert.IsNotNull(db.ArticuloRepository.GetByID(deP1));
                    Assert.IsNull(db.ArticuloRepository.GetByID(deP2));
                    Assert.IsNull(db.ArticuloRepository.GetEntity(a => a.id == deP2));
                }
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void MenuProyecto_Calcular_PorProyecto()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int a = CrearArticulo(p1, "A1", ubicacion: 5);
                int b = CrearArticulo(p1, "A2");
                CrearArticulo(p2, "B1");
                using (var ctx = new DPIEntities())
                {
                    ctx.CalcIncidenciaConjunta.Add(new CalcIncidenciaConjunta { idProyecto = p1, idArticuloA = a, idArticuloB = b, cantidad = 1 });
                    ctx.Proyecto.Find(p1).actualizacionCompleta = true;   // actualizacion completa
                    ctx.SaveChanges();
                }
                using (var db = new UnidadTrabajoDPI(p1))
                    Assert.AreEqual(3, MenuProyecto.Calcular(db));
                using (var db = new UnidadTrabajoDPI(p2))
                    Assert.AreEqual(1, MenuProyecto.Calcular(db));
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // ---------- Escrituras acotadas al proyecto ----------

        private static void CrearParametros(int idProyecto)
        {
            using (var ctx = new DPIEntities())
            {
                ctx.Parametros.Add(ParametrosPorDefecto.Crear(idProyecto));
                ctx.SaveChanges();
            }
        }

        private static Articulo LeerArticulo(int id)
        {
            using (var ctx = new DPIEntities())
                return ctx.Articulo.AsNoTracking().SingleOrDefault(a => a.id == id);
        }

        private static void AssertLanza(Action accion)
        {
            try { accion(); }
            catch (InvalidOperationException) { return; }
            Assert.Fail("se esperaba InvalidOperationException");
        }

        // (a) Update desde la unidad de P1 de unos Parametros de P2 (modelo posteado con idProyecto=P2).
        [TestMethod]
        [TestCategory("BD")]
        public void Update_ParametrosDeOtroProyecto_LanzaYNoModifica()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                CrearParametros(p1);
                CrearParametros(p2);
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    var falso = ParametrosPorDefecto.Crear(p2);
                    falso.nroIndividuos = 7;
                    AssertLanza(() => { db.ParametrosRepository.Update(falso); db.Save(); });
                }
                using (var ctx = new DPIEntities())
                    Assert.AreEqual(1000, ctx.Parametros.AsNoTracking().Single(x => x.idProyecto == p2).nroIndividuos);
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // (a) Update desde P1 de un Articulo de P2 (id de P2, tanto con idProyecto=P2 como "disfrazado" con idProyecto=P1).
        [TestMethod]
        [TestCategory("BD")]
        public void Update_ArticuloDeOtroProyecto_LanzaYNoModifica()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int deP2 = CrearArticulo(p2, "B1");
                foreach (int idDeclarado in new[] { p2, p1 })
                {
                    using (var db = new UnidadTrabajoDPI(p1))
                    {
                        var falso = new Articulo { id = deP2, idProyecto = idDeclarado, codigo = "HACK", descripcion = "x", peso = 1, ventas = 1, ordenes = 1, ubicacion = 0 };
                        AssertLanza(() => { db.ArticuloRepository.Update(falso); db.Save(); });
                    }
                    var fila = LeerArticulo(deP2);
                    Assert.AreEqual("B1", fila.codigo);
                    Assert.AreEqual(p2, fila.idProyecto);
                }
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // (b) Delete(entity) y Delete(id) de una fila de P2 desde P1: lanzan y la fila sigue.
        [TestMethod]
        [TestCategory("BD")]
        public void Delete_DeOtroProyecto_LanzaYLaFilaSigue()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int deP2 = CrearArticulo(p2, "B1");
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    var falso = new Articulo { id = deP2, idProyecto = p2, codigo = "B1", descripcion = "x" };
                    AssertLanza(() => { db.ArticuloRepository.Delete(falso); db.Save(); });
                }
                using (var db = new UnidadTrabajoDPI(p1))
                    AssertLanza(() => { db.ArticuloRepository.Delete((object)deP2); db.Save(); });
                Assert.IsNotNull(LeerArticulo(deP2));
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // (c) Update legitimo (entidad leida y entidad desconectada) y Delete legitimo dentro del propio proyecto.
        [TestMethod]
        [TestCategory("BD")]
        public void Update_YDelete_DelPropioProyecto_Funcionan()
        {
            int p1 = CrearProyecto();
            try
            {
                int a = CrearArticulo(p1, "A1");
                int b = CrearArticulo(p1, "A2");
                CrearParametros(p1);
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    var art = db.ArticuloRepository.GetByID(a);
                    art.ubicacion = 9;
                    db.ArticuloRepository.Update(art);
                    var par = ParametrosPorDefecto.Crear(p1);
                    par.nroIndividuos = 5;
                    db.ParametrosRepository.Update(par);
                    db.ArticuloRepository.Delete((object)b);
                    db.Save();
                }
                Assert.AreEqual(9, LeerArticulo(a).ubicacion);
                Assert.IsNull(LeerArticulo(b));
                using (var ctx = new DPIEntities())
                    Assert.AreEqual(5, ctx.Parametros.AsNoTracking().Single(x => x.idProyecto == p1).nroIndividuos);
            }
            finally { EliminarProyecto(p1); }
        }

        // (d) Cambiar el idProyecto de una entidad existente lanza y no se guarda nada (ni los demas cambios).
        [TestMethod]
        [TestCategory("BD")]
        public void CambiarIdProyecto_DeEntidadExistente_Lanza()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int a = CrearArticulo(p1, "A1");
                int b = CrearArticulo(p1, "A2");
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    var otra = db.ArticuloRepository.GetByID(b);
                    otra.ubicacion = 4;
                    var art = db.ArticuloRepository.GetByID(a);
                    art.idProyecto = p2;
                    AssertLanza(() => db.Save());
                }
                Assert.AreEqual(p1, LeerArticulo(a).idProyecto);
                Assert.AreEqual(0, LeerArticulo(b).ubicacion);
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // Minor 1: un Insert con idProyecto ajeno (distinto de 0) lanza en vez de sobrescribirse.
        [TestMethod]
        [TestCategory("BD")]
        public void Insert_ConIdProyectoAjeno_Lanza()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                using (var db = new UnidadTrabajoDPI(p1))
                {
                    db.ArticuloRepository.Insert(new Articulo { idProyecto = p2, codigo = "X1", descripcion = "x", peso = 1, ventas = 1, ordenes = 1 });
                    AssertLanza(() => db.Save());
                }
                using (var ctx = new DPIEntities())
                    Assert.IsFalse(ctx.Articulo.Any(x => x.codigo == "X1" && (x.idProyecto == p1 || x.idProyecto == p2)));
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // ---------- ProyectoSesion ----------

        [TestMethod]
        public void ProyectoSesion_AbrirYCerrar()
        {
            var s = new SesionFalsa();
            Assert.IsNull(ProyectoSesion.IdProyecto(s));
            Assert.IsNull(ProyectoSesion.IdProyecto(null));
            s["idUsuario"] = "u1";
            Assert.AreEqual("u1", ProyectoSesion.IdUsuario(s));

            ProyectoSesion.Abrir(s, new Proyecto { idProyecto = 7, nombre = "P7" }, 2);
            Assert.AreEqual(7, ProyectoSesion.IdProyecto(s));
            Assert.AreEqual("P7", s["proyecto"]);
            Assert.AreEqual(2, s["opMenu"]);

            ProyectoSesion.Cerrar(s);
            Assert.IsNull(ProyectoSesion.IdProyecto(s));
            Assert.IsNull(s["idProyecto"]);
            Assert.IsNull(s["proyecto"]);
            Assert.AreEqual(0, s["opMenu"]);
            Assert.AreEqual("u1", ProyectoSesion.IdUsuario(s));
        }

        // ---------- [ProyectoActivo] ----------

        private static ActionExecutingContext Contexto(SesionFalsa s, bool ajax = false)
        {
            return new ActionExecutingContext
            {
                HttpContext = new HttpContextFalso(s, new PeticionFalsa(ajax)),
                Controller = new ControladorFalso()
            };
        }

        private static void AssertRedirigeAProyectoIndex(ActionResult r)
        {
            var red = r as RedirectToRouteResult;
            Assert.IsNotNull(red, "se esperaba RedirectToRouteResult");
            Assert.AreEqual("Proyecto", red.RouteValues["controller"]);
            Assert.AreEqual("Index", red.RouteValues["action"]);
        }

        [TestMethod]
        public void Filtro_SinProyectoEnSesion_Redirige()
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-t6";
            var ctx = Contexto(s);
            new ProyectoActivoAttribute().OnActionExecuting(ctx);
            AssertRedirigeAProyectoIndex(ctx.Result);
        }

        // Foco 5: el proyecto activo se ha borrado desde otra pestana.
        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_ProyectoBorrado_RedirigeYCierraSesion()
        {
            int p = CrearProyecto();
            EliminarProyecto(p);
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-t6";
            ProyectoSesion.Abrir(s, new Proyecto { idProyecto = p, nombre = Prefijo }, 3);
            var ctx = Contexto(s);
            new ProyectoActivoAttribute().OnActionExecuting(ctx);
            AssertRedirigeAProyectoIndex(ctx.Result);
            Assert.IsNull(s["idProyecto"]);
            Assert.AreEqual(0, s["opMenu"]);
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_ProyectoBorrado_Ajax_DevuelveJson()
        {
            int p = CrearProyecto();
            EliminarProyecto(p);
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-t6";
            s["idProyecto"] = p;
            var ctx = Contexto(s, ajax: true);
            new ProyectoActivoAttribute().OnActionExecuting(ctx);
            var json = ctx.Result as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            var par = json.Data as ProjectActionResult;
            Assert.IsNotNull(par);
            Assert.IsFalse(par.Success);
            Assert.AreEqual("Seleccione un proyecto", par.ActionMessage);
            Assert.AreEqual(JsonRequestBehavior.AllowGet, json.JsonRequestBehavior);
            Assert.IsNull(s["idProyecto"]);
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_ProyectoAjeno_Redirige()
        {
            int p = CrearProyecto("otro-usuario-t6");
            try
            {
                var s = new SesionFalsa();
                s["idUsuario"] = "u-test-t6";
                s["idProyecto"] = p;
                var ctx = Contexto(s);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                AssertRedirigeAProyectoIndex(ctx.Result);
                Assert.IsNull(s["idProyecto"]);
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Filtro_ProyectoPropio_DejaPasarYPoneViewBag()
        {
            int p = CrearProyecto();
            try
            {
                var s = new SesionFalsa();
                s["idUsuario"] = "u-test-t6";
                s["idProyecto"] = p;
                var ctx = Contexto(s);
                new ProyectoActivoAttribute().OnActionExecuting(ctx);
                Assert.IsNull(ctx.Result);
                Assert.AreEqual(p, (int)ctx.Controller.ViewBag.idProyecto);
                Assert.AreEqual(p, s["idProyecto"]);
            }
            finally { EliminarProyecto(p); }
        }

        // ---------- Dobles hechos a mano ----------

        private class SesionFalsa : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> valores = new Dictionary<string, object>();
            public override bool IsReadOnly { get { return false; } }
            public override object this[string name]
            {
                get { object v; return valores.TryGetValue(name, out v) ? v : null; }
                set { valores[name] = value; }
            }
        }

        private class PeticionFalsa : HttpRequestBase
        {
            private readonly NameValueCollection cabeceras = new NameValueCollection();
            public PeticionFalsa(bool ajax) { if (ajax) cabeceras["X-Requested-With"] = "XMLHttpRequest"; }
            public override NameValueCollection Headers { get { return cabeceras; } }
            public override string this[string key] { get { return cabeceras[key]; } }
        }

        private class HttpContextFalso : HttpContextBase
        {
            private readonly HttpSessionStateBase sesion;
            private readonly HttpRequestBase peticion;
            public HttpContextFalso(HttpSessionStateBase s, HttpRequestBase r) { sesion = s; peticion = r; }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            private readonly System.Collections.IDictionary items = new System.Collections.Hashtable();
            public override System.Collections.IDictionary Items { get { return items; } }
            public override System.Security.Principal.IPrincipal User { get; set; }
        }

        private class ControladorFalso : Controller { }
    }
}
