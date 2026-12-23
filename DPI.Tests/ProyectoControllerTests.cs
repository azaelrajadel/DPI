using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Security.Principal;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using DPI.Servicios;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Pruebas de ProyectoController contra la BD DPI real (sin tocar la BD Usuarios): la pertenencia a la empresa se
    // simula sobrescribiendo PerteneceALaEmpresa/IdsEmpresa. Cada prueba borra en finally, con sp_EliminarProyecto,
    // todos los proyectos de los usuarios sinteticos "u-test-t7*".
    [TestClass]
    public class ProyectoControllerTests
    {
        private const string Prefijo = "__test_t7__";
        private const string Yo = "u-test-t7";
        private const string Colega = "u-test-t7-colega";   // misma empresa que Yo
        private const string Ajeno = "u-test-t7-ajeno";     // otra empresa

        // ---------- Utilidades de BD ----------

        private static int CrearProyecto(string idUsuario, string nombre = Prefijo, bool conParametros = true, int nroIndividuos = 1000)
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = nombre, cliente = "cliente", elaborado = "ela", aprobado = "apr", fecha = DateTime.Now, idUsuario = idUsuario };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
                if (conParametros)
                {
                    var par = ParametrosPorDefecto.Crear(p.idProyecto);
                    par.nroIndividuos = nroIndividuos;
                    ctx.Parametros.Add(par);
                    ctx.SaveChanges();
                }
                return p.idProyecto;
            }
        }

        private static Proyecto Leer(int id)
        {
            using (var ctx = new DPIEntities())
                return ctx.Proyecto.AsNoTracking().FirstOrDefault(p => p.idProyecto == id);
        }

        private static Parametros LeerParametros(int id)
        {
            using (var ctx = new DPIEntities())
                return ctx.Parametros.AsNoTracking().FirstOrDefault(p => p.idProyecto == id);
        }

        private static List<Proyecto> ProyectosDe(string idUsuario)
        {
            using (var ctx = new DPIEntities())
                return ctx.Proyecto.AsNoTracking().Where(p => p.idUsuario == idUsuario).ToList();
        }

        // Borra todos los proyectos de los usuarios de prueba.
        private static void Limpiar()
        {
            using (var ctx = new DPIEntities())
            {
                var ids = ctx.Proyecto.Where(p => p.idUsuario.StartsWith("u-test-t7")).Select(p => p.idProyecto).ToList();
                foreach (var id in ids)
                    ctx.Database.ExecuteSqlCommand("EXEC dbo.sp_EliminarProyecto @p0", id);
            }
        }

        private static ProyectoControllerPrueba Controlador(SesionFalsa sesion = null)
        {
            var s = sesion ?? new SesionFalsa();
            if (s["idUsuario"] == null) s["idUsuario"] = Yo;
            var c = new ProyectoControllerPrueba();
            c.ControllerContext = new ControllerContext(new HttpContextFalso(s), new RouteData(), c);
            return c;
        }

        private static ProjectActionResult Resultado(ActionResult r)
        {
            var json = r as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            var par = json.Data as ProjectActionResult;
            Assert.IsNotNull(par, "se esperaba ProjectActionResult");
            return par;
        }

        private static void AssertNoEncontrado(ActionResult r)
        {
            if (r is HttpNotFoundResult) return;
            var par = Resultado(r);
            Assert.IsFalse(par.Success);
            Assert.AreEqual(ProyectoController.MensajeNoEncontrado, par.ErrorMessage);
        }

        private static void AssertIgual(Proyecto antes, Proyecto despues)
        {
            Assert.IsNotNull(despues, "el proyecto ya no existe");
            Assert.AreEqual(antes.nombre, despues.nombre);
            Assert.AreEqual(antes.cliente, despues.cliente);
            Assert.AreEqual(antes.elaborado, despues.elaborado);
            Assert.AreEqual(antes.aprobado, despues.aprobado);
            Assert.AreEqual(antes.idUsuario, despues.idUsuario);
        }

        // ---------- Foco 1: proyecto de otra empresa = inexistente ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Cargar_ProyectoDeOtraEmpresa_NoEncontradoYSinSesion()
        {
            try
            {
                int p = CrearProyecto(Ajeno);
                var s = new SesionFalsa();
                var c = Controlador(s);
                AssertNoEncontrado(c.Cargar(p));
                Assert.IsNull(s["idProyecto"]);
                Assert.IsNull(s["proyecto"]);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Cargar_Inexistente_NoEncontrado()
        {
            AssertNoEncontrado(Controlador().Cargar(-1));
        }

        [TestMethod]
        [TestCategory("BD")]
        public void DatosGenerales_Get_ProyectoDeOtraEmpresa_HttpNotFound()
        {
            try
            {
                int p = CrearProyecto(Ajeno);
                Assert.IsInstanceOfType(Controlador().DatosGenerales(p), typeof(HttpNotFoundResult));
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void DatosGenerales_Post_ProyectoDeOtraEmpresa_NoEncontradoYSinCambios()
        {
            try
            {
                int p = CrearProyecto(Ajeno);
                var antes = Leer(p);
                var hack = new Proyecto { idProyecto = p, nombre = "HACK", cliente = "HACK", elaborado = "HACK", aprobado = "HACK", idUsuario = Yo };
                AssertNoEncontrado(Controlador().DatosGenerales(p, hack));
                AssertIgual(antes, Leer(p));
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_ProyectoDeOtraEmpresa_NoEncontradoYNoCreaNada()
        {
            try
            {
                int p = CrearProyecto(Ajeno);
                AssertNoEncontrado(Controlador().Copiar(p));
                Assert.AreEqual(0, ProyectosDe(Yo).Count);
                Assert.AreEqual(1, ProyectosDe(Ajeno).Count);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Eliminar_ProyectoDeOtraEmpresa_NoEncontradoYSigueExistiendo()
        {
            try
            {
                int p = CrearProyecto(Ajeno);
                var antes = Leer(p);
                AssertNoEncontrado(Controlador().Eliminar(p));
                AssertIgual(antes, Leer(p));
                Assert.IsNotNull(LeerParametros(p));
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Index_SoloListaProyectosDeLaEmpresa()
        {
            try
            {
                int propio = CrearProyecto(Yo);
                int deColega = CrearProyecto(Colega);
                int ajeno = CrearProyecto(Ajeno);
                var vista = Controlador().Index() as ViewResult;
                Assert.IsNotNull(vista, "se esperaba ViewResult");
                var ids = ((IEnumerable<Proyecto>)vista.Model).Select(p => p.idProyecto).ToList();
                CollectionAssert.Contains(ids, propio);
                CollectionAssert.Contains(ids, deColega);
                CollectionAssert.DoesNotContain(ids, ajeno);
            }
            finally { Limpiar(); }
        }

        // ---------- Nuevo ----------

        [TestMethod]
        public void Nuevo_Get_RellenaLosValoresPorDefecto()
        {
            var vista = Controlador().Nuevo() as ViewResult;
            Assert.IsNotNull(vista, "se esperaba ViewResult");
            Assert.AreEqual("DatosGenerales", vista.ViewName);
            var p = vista.Model as Proyecto;
            Assert.IsNotNull(p, "el modelo debe ser un Proyecto");
            Assert.AreEqual("Proyecto 1", p.nombre);
            Assert.AreEqual("Cliente 1", p.cliente);
            Assert.AreEqual("Proyectista 1", p.elaborado);
            Assert.AreEqual("Jefe de Dpto 1", p.aprobado);
        }

        [TestMethod]
        public void Menu_NoCreaOpcionParaElProyectoActivo()
        {
            // El nombre del proyecto activo no debe aparecer como opcion del menu lateral.
            var ruta = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI\Views\Shared\_Menu.cshtml"));
            Assert.IsTrue(System.IO.File.Exists(ruta), "no se encuentra " + ruta);
            string menu = System.IO.File.ReadAllText(ruta);
            StringAssert.DoesNotMatch(menu, new System.Text.RegularExpressions.Regex("proyecto-activo"));
            StringAssert.DoesNotMatch(menu, new System.Text.RegularExpressions.Regex(@"Session\[""proyecto""\]"));
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Nuevo_Post_IgnoraIdUsuarioEIdProyectoDelCliente_CreaParametrosYAbre()
        {
            try
            {
                var s = new SesionFalsa();
                var c = Controlador(s);
                var form = new Proyecto { idProyecto = 999999, nombre = Prefijo + "nuevo", cliente = "cli", elaborado = "e", aprobado = "a", idUsuario = Ajeno };
                var par = Resultado(c.Nuevo(form));
                Assert.IsTrue(par.Success, par.ErrorMessage);

                Assert.AreEqual(0, ProyectosDe(Ajeno).Count);
                var mios = ProyectosDe(Yo);
                Assert.AreEqual(1, mios.Count);
                var creado = mios[0];
                Assert.AreNotEqual(999999, creado.idProyecto);
                Assert.AreEqual(Prefijo + "nuevo", creado.nombre);
                Assert.AreEqual("cli", creado.cliente);
                Assert.IsTrue((DateTime.Now - creado.fecha).TotalMinutes < 5);

                var parametros = LeerParametros(creado.idProyecto);
                Assert.IsNotNull(parametros, "el proyecto nuevo debe tener su fila de Parametros");
                Assert.AreEqual(1000000, parametros.nroSimulaciones);

                Assert.AreEqual(creado.idProyecto, s["idProyecto"]);
                Assert.AreEqual(creado.nombre, s["proyecto"]);
                Assert.AreEqual(1, s["opMenu"]);
            }
            finally { Limpiar(); }
        }

        // ---------- Cargar / DatosGenerales propios ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Cargar_ProyectoDeLaEmpresa_AbreConNivelDeMenu()
        {
            try
            {
                int p = CrearProyecto(Colega);
                var s = new SesionFalsa();
                Assert.IsTrue(Resultado(Controlador(s).Cargar(p)).Success);
                Assert.AreEqual(p, s["idProyecto"]);
                Assert.AreEqual(Prefijo, s["proyecto"]);
                Assert.AreEqual(1, s["opMenu"]);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void DatosGenerales_Get_Propio_DevuelveLaVista()
        {
            try
            {
                int p = CrearProyecto(Yo);
                var vista = Controlador().DatosGenerales(p) as ViewResult;
                Assert.IsNotNull(vista);
                Assert.AreEqual(p, ((Proyecto)vista.Model).idProyecto);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void DatosGenerales_Post_Propio_ActualizaSinCambiarPropietarioYCreaParametrosSiFaltan()
        {
            try
            {
                int p = CrearProyecto(Colega, conParametros: false);
                var s = new SesionFalsa();
                s["idProyecto"] = p;
                s["proyecto"] = Prefijo;
                var form = new Proyecto { idProyecto = 12345, nombre = Prefijo + "editado", cliente = "c2", elaborado = "e2", aprobado = "a2", idUsuario = Ajeno };
                Assert.IsTrue(Resultado(Controlador(s).DatosGenerales(p, form)).Success);

                var fila = Leer(p);
                Assert.AreEqual(Prefijo + "editado", fila.nombre);
                Assert.AreEqual("c2", fila.cliente);
                Assert.AreEqual("e2", fila.elaborado);
                Assert.AreEqual("a2", fila.aprobado);
                Assert.AreEqual(Colega, fila.idUsuario);
                Assert.IsNotNull(LeerParametros(p));
                Assert.AreEqual(Prefijo + "editado", s["proyecto"]);
            }
            finally { Limpiar(); }
        }

        // ---------- Copiar ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_NombreRecortadoA50_DelUsuarioActual_ConParametrosPropios()
        {
            try
            {
                string largo = (Prefijo + new string('x', 50)).Substring(0, 48);
                int origen = CrearProyecto(Colega, largo, nroIndividuos: 7);
                var par = Resultado(Controlador().Copiar(origen));
                Assert.IsTrue(par.Success, par.ErrorMessage);

                var copias = ProyectosDe(Yo);
                Assert.AreEqual(1, copias.Count);
                var copia = copias[0];
                Assert.AreNotEqual(origen, copia.idProyecto);
                Assert.AreEqual((largo + "_copia").Substring(0, 50), copia.nombre);
                Assert.IsTrue(copia.nombre.Length <= 50);
                var parCopia = LeerParametros(copia.idProyecto);
                Assert.IsNotNull(parCopia);
                Assert.AreEqual(7, parCopia.nroIndividuos);
                Assert.IsNotNull(LeerParametros(origen));
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_OrigenSinParametros_LaCopiaTieneParametrosPorDefecto()
        {
            try
            {
                int origen = CrearProyecto(Yo, Prefijo + "orig", conParametros: false);
                Assert.IsTrue(Resultado(Controlador().Copiar(origen)).Success);
                var copia = ProyectosDe(Yo).Single(p => p.idProyecto != origen);
                Assert.AreEqual(Prefijo + "orig_copia", copia.nombre);
                Assert.IsNotNull(LeerParametros(copia.idProyecto));
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_SiFallaLaCopia_NoQuedaProyectoDestino()
        {
            try
            {
                int origen = CrearProyecto(Yo);
                var c = Controlador();
                c.FallarCopia = true;
                Assert.IsFalse(Resultado(c.Copiar(origen)).Success);
                Assert.AreEqual(1, ProyectosDe(Yo).Count);
            }
            finally { Limpiar(); }
        }

        // XSS: los mensajes se pintan como HTML en formSubmit; el nombre debe ir codificado.
        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_NombreConHtml_ElMensajeLoCodifica()
        {
            try
            {
                int origen = CrearProyecto(Colega, "<img src=x onerror=alert(1)>");
                var par = Resultado(Controlador().Copiar(origen));
                Assert.IsTrue(par.Success, par.ErrorMessage);
                StringAssert.DoesNotMatch(par.ActionMessage, new System.Text.RegularExpressions.Regex("<img"));
                StringAssert.Contains(par.ActionMessage, "&lt;img");
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_SiElSpLanzaError_NoQuedaProyectoDestino()
        {
            try
            {
                int origen = CrearProyecto(Yo);
                var c = Controlador();
                c.OrigenSp = -1;
                Assert.IsFalse(Resultado(c.Copiar(origen)).Success);
                Assert.AreEqual(1, ProyectosDe(Yo).Count);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Copiar_YEliminar_ConProcesoEnCurso_Rechazan()
        {
            try
            {
                int p = CrearProyecto(Yo);
                var c = Controlador();
                c.Ocupados.Add(p);
                var r1 = Resultado(c.Copiar(p));
                Assert.IsFalse(r1.Success);
                Assert.AreEqual(ProyectoController.MensajeOcupado, r1.ErrorMessage);
                var r2 = Resultado(c.Eliminar(p));
                Assert.IsFalse(r2.Success);
                Assert.AreEqual(ProyectoController.MensajeOcupado, r2.ErrorMessage);
                Assert.AreEqual(1, ProyectosDe(Yo).Count);
            }
            finally { Limpiar(); }
        }

        // ---------- Eliminar ----------

        [TestMethod]
        [TestCategory("BD")]
        public void Eliminar_ElActivo_LoBorraYCierraLaSesion()
        {
            try
            {
                int p = CrearProyecto(Colega);
                var s = new SesionFalsa();
                ProyectoSesion.Abrir(s, new Proyecto { idProyecto = p, nombre = Prefijo }, 2);
                Assert.IsTrue(Resultado(Controlador(s).Eliminar(p)).Success);
                Assert.IsNull(Leer(p));
                Assert.IsNull(s["idProyecto"]);
                Assert.AreEqual(0, s["opMenu"]);
                Assert.AreEqual(Yo, s["idUsuario"]);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void Eliminar_OtroQueNoEsElActivo_NoTocaLaSesion()
        {
            try
            {
                int activo = CrearProyecto(Yo), otro = CrearProyecto(Yo);
                var s = new SesionFalsa();
                ProyectoSesion.Abrir(s, new Proyecto { idProyecto = activo, nombre = Prefijo }, 2);
                Assert.IsTrue(Resultado(Controlador(s).Eliminar(otro)).Success);
                Assert.IsNull(Leer(otro));
                Assert.AreEqual(activo, s["idProyecto"]);
                Assert.AreEqual(2, s["opMenu"]);
            }
            finally { Limpiar(); }
        }

        // ---------- Dobles hechos a mano ----------

        private class ProyectoControllerPrueba : ProyectoController
        {
            public bool FallarCopia;
            public int? OrigenSp;   // si se da, sp_CopiarProyecto recibe este origen (p.ej. inexistente, para que falle en SQL)
            public readonly HashSet<int> Ocupados = new HashSet<int>();

            // Empresa simulada: Yo y Colega son de la misma; Ajeno de otra.
            private static readonly string[] Empresa = { Yo, Colega };

            protected override bool PerteneceALaEmpresa(string idPropietario, string idUsuario)
            {
                return idPropietario == idUsuario || (Empresa.Contains(idUsuario) && Empresa.Contains(idPropietario));
            }

            protected override IEnumerable<string> IdsEmpresa(string idUsuario)
            {
                return Empresa.Contains(idUsuario) ? Empresa : new[] { idUsuario };
            }

            protected override bool Ocupado(int idProyecto)
            {
                return Ocupados.Contains(idProyecto);
            }

            protected override void EjecutarCopia(DPIEntities ctx, int idOrigen, int idDestino)
            {
                if (FallarCopia) throw new InvalidOperationException("fallo simulado de sp_CopiarProyecto");
                base.EjecutarCopia(ctx, OrigenSp ?? idOrigen, idDestino);
            }
        }

        private class SesionFalsa : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> valores = new Dictionary<string, object>();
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
            public HttpContextFalso(HttpSessionStateBase s) { sesion = s; }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override IPrincipal User { get { return null; } set { } }
        }
    }
}
