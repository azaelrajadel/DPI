using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Helpers;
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
    // Pendientes del programa (P1-P6): mensaje fijo al fallar Parametros/Guardar, colecciones vacias en Ubicaciones y
    // Datos Calculados, nivel de menu 2 solo con la actualizacion completa (marcador Proyecto.actualizacionCompleta),
    // mensajes de respuesta en el cliente (mensajeDeRespuesta), datos de usuario en los dialogos HTML y proteccion
    // antiforgery (CSRF) centralizada. Las de BD crean proyectos "__pend__" del usuario "u-test-pend" y los borran en
    // finally.
    [TestClass]
    public class PendientesTests
    {
        private const string Prefijo = "__pend__";
        private const string Yo = "u-test-pend";
        private const string Xss = "<img src=x onerror=alert(1)>";

        // ---------- Utilidades de BD ----------

        private static int CrearProyecto(string nombre = Prefijo, bool conParametros = true)
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = nombre, cliente = "pend", elaborado = "e", aprobado = "a", fecha = DateTime.Now, idUsuario = Yo };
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

        // Borra todos los proyectos del usuario de prueba (y sus instancias en memoria).
        private static void Limpiar()
        {
            foreach (string id in AyudaImport.Filas("SELECT idProyecto FROM dbo.Proyecto WHERE idUsuario = @p0", Yo))
                AyudaImport.EliminarProyecto(int.Parse(id));
        }

        private static int Articulo(int p, string codigo, string descripcion, int ventas = 0, int ordenes = 0, int ubicacion = 0)
        {
            return int.Parse(AyudaImport.Filas(
                "INSERT INTO dbo.Articulo (codigo, descripcion, peso, ventas, ordenes, ubicacion, idProyecto) OUTPUT INSERTED.id VALUES (@p1, @p2, 1, @p3, @p4, @p5, @p0)",
                p, codigo, descripcion, ventas, ordenes, ubicacion).Single());
        }

        // Maestro de 5 articulos y un RowData con el que los 4 pasos de "Actualizar" producen relaciones.
        private static void DatosParaActualizar(int p)
        {
            Articulo(p, "TOP", "Artículo más vendido");
            Articulo(p, "B", "b");
            for (int i = 0; i < 3; i++) Articulo(p, "A" + i, "a" + i);
            for (int n = 1; n <= 6; n++)
            {
                AyudaImport.CrearRowData(p, "P" + n, "TOP", 50);
                AyudaImport.CrearRowData(p, "P" + n, "B", 10);
                AyudaImport.CrearRowData(p, "P" + n, "A" + (n % 3), 1);
            }
        }

        private static int Marcador(int p)
        {
            return int.Parse(AyudaImport.Filas("SELECT CAST(actualizacionCompleta AS int) FROM dbo.Proyecto WHERE idProyecto = @p0", p).Single());
        }

        private static int NivelMenu(int p)
        {
            using (var db = new DPI.DAL.Repositorios.UnidadTrabajoDPI(p)) return MenuProyecto.Calcular(db);
        }

        private static SesionFalsa SesionDe(int idProyecto)
        {
            var s = new SesionFalsa();
            s["idUsuario"] = Yo;
            s["idProyecto"] = idProyecto;
            return s;
        }

        private static T Con<T>(T c, int idProyecto, HttpContextFalso http = null) where T : Controller
        {
            c.ControllerContext = new ControllerContext(http ?? new HttpContextFalso(SesionDe(idProyecto)), new RouteData(), c);
            return c;
        }

        private static readonly Func<WarehouseController, ActionResult>[] CuatroPasos =
        {
            c => c.ActualizarTablaPedidos(), c => c.ActualizarVentasLineas(),
            c => c.ActualizarRelacionesProductos(), c => c.ActualizarIndicadores()
        };

        // Ejecuta los 4 pasos como la pagina (se para en el primero que falla); devuelve el indice del que fallo o -1.
        private static int Actualizar(int p)
        {
            for (int i = 0; i < CuatroPasos.Length; i++)
            {
                using (var c = Con(new WarehouseController(), p))
                {
                    var r = CuatroPasos[i](c);
                    if (!(bool)Propiedad(r, "success")) return i;
                }
            }
            return -1;
        }

        private static object Propiedad(ActionResult r, string nombre)
        {
            var json = r as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            var prop = json.Data.GetType().GetProperty(nombre);
            Assert.IsNotNull(prop, "falta la propiedad " + nombre);
            return prop.GetValue(json.Data);
        }

        private static ProjectActionResult Par(ActionResult r)
        {
            var json = r as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            Assert.IsInstanceOfType(json.Data, typeof(ProjectActionResult));
            return (ProjectActionResult)json.Data;
        }

        private static string RutaWeb(string relativa)
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI", relativa));
        }

        private static string Leer(string relativa)
        {
            return File.ReadAllText(RutaWeb(relativa));
        }

        // ======================= P1. Parametros/Guardar: mensaje fijo =======================

        // Error inesperado al guardar (aqui: el proyecto se ha borrado y la fila de Parametros no se puede insertar):
        // mensaje legible fijo, sin el texto de la excepcion (EF/SQL).
        [TestMethod, TestCategory("BD")]
        public void P1_Guardar_ErrorInesperado_MensajeFijoSinDetalle()
        {
            try
            {
                int p = CrearProyecto(conParametros: false);
                var c = Con(new ParametrosController(), p);
                AyudaImport.EliminarProyecto(p);
                var r = Par(c.Guardar(ParametrosPorDefecto.Crear(p)));
                Assert.IsFalse(r.Success);
                Assert.IsFalse(r.HasValidationErrors);
                Assert.AreEqual(ParametrosController.MensajeErrorGuardar, r.ErrorMessage);
                Assert.AreEqual("Ocurrió un error al guardar los parámetros. Inténtelo de nuevo.", ParametrosController.MensajeErrorGuardar);
            }
            finally { Limpiar(); }
        }

        [TestMethod]
        public void P1_Guardar_NoDevuelveElMensajeDeLaExcepcion()
        {
            string fuente = Leer(@"Controllers\ParametrosController.cs");
            Assert.IsFalse(Regex.IsMatch(fuente, @"\+\s*e\.Message"), "no se concatena e.Message");
            StringAssert.Contains(fuente, "Trace.TraceError");
        }

        // ======================= P2. Colecciones vacias =======================

        // Proyecto ubicado sin relaciones mixtas (pocas relaciones fuertes): antes Max/Min/Average lanzaban.
        [TestMethod, TestCategory("BD")]
        public void P2_Ubicaciones_SinRelacionesMixtas_DistanciasCeroSinExcepcion()
        {
            try
            {
                int p = CrearProyecto();
                Articulo(p, "U1", "u1", 5, 2, 1);
                Articulo(p, "U2", "u2", 3, 1, 2);
                using (var c = Con(new WarehouseController(), p))
                {
                    var v = c.Ubicaciones(null) as ViewResult;
                    Assert.IsNotNull(v);
                    var m = (vResUbicacion)v.Model;
                    Assert.AreEqual(0, m.relacionesMixtas.Count());
                    Assert.AreEqual(0, m.maxCantidad);
                    Assert.AreEqual(0, m.minCantidad);
                    Assert.AreEqual(0, m.avgCantidad);
                    Assert.AreEqual(2, m.articulos.Count());
                }
            }
            finally { Limpiar(); }
        }

        [TestMethod, TestCategory("BD")]
        public void P2_Ubicaciones_ConRelaciones_CalculaLasDistancias()
        {
            try
            {
                int p = CrearProyecto();
                int a = Articulo(p, "U1", "u1", 5, 2, 1), b = Articulo(p, "U2", "u2", 3, 1, 2), d = Articulo(p, "U3", "u3", 3, 1, 3);
                AyudaImport.Ejecutar("INSERT INTO dbo.IndicadoresRelMixtas (idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia, idProyecto) VALUES (@p1, 'u1', @p2, 'u2', 4, 2, @p0), (@p1, 'u1', @p3, 'u3', 3, 5, @p0)", p, a, b, d);
                using (var c = Con(new WarehouseController(), p))
                {
                    var m = (vResUbicacion)((ViewResult)c.Ubicaciones(null)).Model;
                    Assert.AreEqual(2, m.relacionesMixtas.Count());
                    Assert.AreEqual(5, m.maxCantidad);
                    Assert.AreEqual(2, m.minCantidad);
                    Assert.AreEqual(3, m.avgCantidad);
                }
            }
            finally { Limpiar(); }
        }

        // La vista muestra «-» en las distancias y un aviso en la tabla cuando no hay relaciones.
        [TestMethod]
        public void P2_VistaUbicaciones_SinRelaciones_MuestraGuion()
        {
            string vista = Leer(@"Views\Warehouse\Ubicaciones.cshtml");
            StringAssert.Contains(vista, "var hayRelaciones = Model.relacionesMixtas.Any();");
            foreach (var campo in new[] { "minCantidad", "maxCantidad", "avgCantidad" })
                StringAssert.Contains(vista, "@(hayRelaciones ? Model." + campo + ".ToString(\"N0\") : \"-\")");
            StringAssert.Contains(vista, "No hay relaciones fuertes entre las referencias A y el resto.");
        }

        // Proyecto sin fila de Parametros ni calculados: Datos Calculados no lanza (antes NullReferenceException).
        [TestMethod, TestCategory("BD")]
        public void P2_DatosCalculados_SinParametrosNiRelaciones_NoLanzan()
        {
            try
            {
                int p = CrearProyecto(conParametros: false);
                Articulo(p, "A1", "a1");
                using (var c = Con(new RowDataController(), p))
                {
                    var res = c.Resumen() as ViewResult;
                    Assert.IsNotNull(res);
                    var m = (vResRowData)res.Model;
                    Assert.AreEqual(0, m.relacionesMixtas.Count());
                    Assert.AreEqual(0, m.top20Indices.Count());
                }
                using (var c = Con(new RowDataController(), p))
                    Assert.IsInstanceOfType(c.Relaciones(), typeof(ViewResult));
                using (var c = Con(new RowDataController(), p))
                    Assert.IsInstanceOfType(c.RenderTableRows(0, 50), typeof(PartialViewResult), "no debe responder el JSON de error");
                using (var c = Con(new ArticuloController(), p))
                    Assert.IsInstanceOfType(c.Resumen(null), typeof(ViewResult));
            }
            finally { Limpiar(); }
        }

        // ======================= P3. Nivel 2 solo con la actualizacion completa =======================

        // El paso 4 falla (proyecto sin Parametros) despues de que el paso 3 deje relaciones: el menu NO sube a 2.
        [TestMethod, TestCategory("BD")]
        public void P3_FallaElPaso4_ElNivelNoSubeA2()
        {
            try
            {
                int p = CrearProyecto(conParametros: false);
                DatosParaActualizar(p);
                Assert.AreEqual(3, Actualizar(p), "falla el paso 4");
                Assert.IsTrue(AyudaImport.Contar("CalcIncidenciaConjunta", p) > 0, "el paso 3 dejo relaciones");
                Assert.AreEqual(0, Marcador(p));
                Assert.AreEqual(1, NivelMenu(p));
            }
            finally { Limpiar(); }
        }

        // Exito -> nivel 2 y marcador; un fallo posterior del paso 4 lo vuelve a bajar a 1.
        [TestMethod, TestCategory("BD")]
        public void P3_Exito_Nivel2_YUnFalloPosteriorDelPaso4_LoBaja()
        {
            try
            {
                int p = CrearProyecto();
                DatosParaActualizar(p);
                Assert.AreEqual(-1, Actualizar(p));
                Assert.AreEqual(1, Marcador(p));
                Assert.AreEqual(2, NivelMenu(p));

                AyudaImport.Ejecutar("DELETE FROM dbo.Parametros WHERE idProyecto = @p0", p);
                Assert.AreEqual(3, Actualizar(p), "ahora falla el paso 4");
                Assert.AreEqual(0, Marcador(p));
                Assert.AreEqual(1, NivelMenu(p));
            }
            finally { Limpiar(); }
        }

        // Cada paso invalida el marcador al empezar (p. ej. un paso 1 suelto tras una actualizacion completa).
        [TestMethod, TestCategory("BD")]
        public void P3_CualquierPasoInvalidaElMarcadorAlEmpezar()
        {
            try
            {
                int p = CrearProyecto();
                DatosParaActualizar(p);
                Assert.AreEqual(-1, Actualizar(p));
                for (int i = 0; i < 3; i++)
                {
                    AyudaImport.Ejecutar("UPDATE dbo.Proyecto SET actualizacionCompleta = 1 WHERE idProyecto = @p0", p);
                    using (var c = Con(new WarehouseController(), p))
                        Assert.AreEqual(true, Propiedad(CuatroPasos[i](c), "success"));
                    Assert.AreEqual(0, Marcador(p), "paso " + (i + 1));
                }
            }
            finally { Limpiar(); }
        }

        // Reimportar el RowData o el maestro con exito baja el nivel (y el marcador).
        [TestMethod, TestCategory("BD")]
        public void P3_ReimportarRowDataOMaestro_BajaElNivel()
        {
            try
            {
                int p = CrearProyecto();
                DatosParaActualizar(p);
                Assert.AreEqual(-1, Actualizar(p));
                Assert.AreEqual(2, NivelMenu(p));
                var r = AyudaImport.ImportarCsv(p, "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;TOP;3\r\n01/01/2023;100;B;1\r\n");
                Assert.AreEqual("Completado", r.Status, r.ToString());
                Assert.AreEqual(0, Marcador(p));
                Assert.AreEqual(1, NivelMenu(p));

                Assert.AreEqual(-1, Actualizar(p));
                Assert.AreEqual(2, NivelMenu(p));
                var m = AyudaImport.ImportarMaestro(p, AyudaImport.Xlsx(new[] { AyudaImport.F("CodProd", "Descripcion", "Peso"), AyudaImport.F("TOP", "top", 1), AyudaImport.F("B", "b", 1) }));
                StringAssert.StartsWith(m.Status, "Completado", m.ToString());
                Assert.AreEqual(0, Marcador(p));
                Assert.AreEqual(1, NivelMenu(p));
            }
            finally { Limpiar(); }
        }

        // Una importacion fallida no toca el marcador (los datos anteriores se mantienen).
        [TestMethod, TestCategory("BD")]
        public void P3_ImportacionFallida_ConservaElNivel()
        {
            try
            {
                int p = CrearProyecto();
                DatosParaActualizar(p);
                Assert.AreEqual(-1, Actualizar(p));
                var r = AyudaImport.ImportarCsv(p, "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;TOP;x\r\n");
                StringAssert.StartsWith(r.Status, "Error: ");
                Assert.AreEqual(1, Marcador(p));
                Assert.AreEqual(2, NivelMenu(p));
            }
            finally { Limpiar(); }
        }

        // La copia de un proyecto actualizado conserva el marcador (lleva tambien sus calculados).
        [TestMethod, TestCategory("BD")]
        public void P3_Copiar_ConservaElMarcador()
        {
            try
            {
                int p = CrearProyecto();
                DatosParaActualizar(p);
                Assert.AreEqual(-1, Actualizar(p));
                var c = Con(new ProyectoPrueba(), p);
                var r = Par(c.Copiar(p));
                Assert.IsTrue(r.Success, r.ErrorMessage);
                int copia = (int)r.Data.GetType().GetProperty("idProyecto").GetValue(r.Data);
                Assert.AreEqual(1, Marcador(copia));
                Assert.AreEqual(2, NivelMenu(copia));
            }
            finally { Limpiar(); }
        }

        // Proyecto pequeño legitimo: menos de 5 articulos con ventas (Top 20 vacio) y sin relaciones mixtas: la
        // actualizacion termina bien y el nivel es 2 (el criterio no depende de que haya filas en los indicadores).
        [TestMethod, TestCategory("BD")]
        public void P3_ProyectoPequeno_SinTop20NiRelacionesMixtas_Nivel2()
        {
            try
            {
                int p = CrearProyecto();
                Articulo(p, "X1", "x1");
                Articulo(p, "X2", "x2");
                AyudaImport.CrearRowData(p, "Q1", "X1", 1);
                AyudaImport.CrearRowData(p, "Q1", "X2", 1);
                Assert.AreEqual(-1, Actualizar(p));
                Assert.AreEqual(0, AyudaImport.Contar("IndicadoresRelMixtas", p));
                Assert.AreEqual(2, NivelMenu(p));
            }
            finally { Limpiar(); }
        }

        // ======================= P4. mensajeDeRespuesta en el cliente =======================

        private static readonly string[] VistasConMensajesDeRespuesta =
        {
            @"Views\Warehouse\Ubicar.cshtml", @"Views\Warehouse\Actualizar.cshtml", @"Views\Articulo\Index.cshtml",
            @"Views\RowData\Datos.cshtml", @"Views\RowData\Relaciones.cshtml"
        };

        [TestMethod]
        public void P4_VistasUsanMensajeDeRespuesta_YNoLeenMessageDirectamente()
        {
            foreach (string v in VistasConMensajesDeRespuesta)
            {
                string texto = Leer(v);
                StringAssert.Contains(texto, "mensajeDeRespuesta(", v);
                var directos = Regex.Matches(texto, @"\b(response|data|result|respuesta)\.(message|Message|ErrorMessage|ActionMessage)\b");
                Assert.AreEqual(0, directos.Count, v + ": " + string.Join(", ", directos.Cast<Match>().Select(m => m.Value)));
            }
            string ubicar = Leer(@"Views\Warehouse\Ubicar.cshtml");
            Assert.IsFalse(ubicar.Contains("'Error: ' + response.message"));
        }

        [TestMethod]
        public void P4_MensajeDeRespuesta_DefinidaEnDpiCommon()
        {
            string js = Leer(@"Scripts\DPI\DPI-common.js");
            StringAssert.Matches(js, new Regex(@"function mensajeDeRespuesta\(response, porDefecto\) \{"));
            foreach (var campo in new[] { "'message'", "'Message'", "'ErrorMessage'", "'ActionMessage'" })
                StringAssert.Contains(js, campo);
            Assert.IsFalse(Regex.IsMatch(js, @"function showMessage\b"));
        }

        // Comportamiento de la funcion ejecutada con el motor JScript de Windows (cscript).
        [TestMethod]
        public void P4_MensajeDeRespuesta_Comportamiento()
        {
            string js = Leer(@"Scripts\DPI\DPI-common.js");
            Match f = Regex.Match(js, @"function mensajeDeRespuesta\(response, porDefecto\) \{.*?\r?\n\}", RegexOptions.Singleline);
            Assert.IsTrue(f.Success, "no se encuentra la funcion");
            string prueba = f.Value + "\r\n" +
                "var r = [];\r\n" +
                "r.push(mensajeDeRespuesta({ message: 'a' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ Message: 'b' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ Success: false, ErrorMessage: 'c', ActionMessage: '' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ Success: false, ActionMessage: 'd' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ message: 'e', ErrorMessage: 'x' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta(null, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta(undefined, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({}, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ message: '  ' }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta({ message: 5 }, 'D'));\r\n" +
                "r.push(mensajeDeRespuesta('texto', 'D'));\r\n" +
                "r.push('[' + mensajeDeRespuesta({}) + ']');\r\n" +
                "WScript.Echo(r.join('|'));\r\n";
            string fichero = Path.Combine(Path.GetTempPath(), "dpi_pend_" + Guid.NewGuid().ToString("N") + ".js");
            File.WriteAllText(fichero, prueba, Encoding.ASCII);
            try
            {
                var psi = new ProcessStartInfo("cscript.exe", "//nologo //E:jscript \"" + fichero + "\"")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    string salida = proc.StandardOutput.ReadToEnd().Trim();
                    string error = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(30000);
                    Assert.AreEqual("a|b|c|d|e|D|D|D|D|D|D|[]", salida, error);
                }
            }
            finally { File.Delete(fichero); }
        }

        // El filtro de proyecto activo pone el texto tambien en ErrorMessage (lo lee mensajeDeRespuesta).
        [TestMethod]
        public void P4_RechazoDelProyectoActivo_LlevaErrorMessage()
        {
            var http = new HttpContextFalso(new SesionFalsa());
            http.Peticion.Headers["X-Requested-With"] = "XMLHttpRequest";
            var ctx = new ActionExecutingContext { HttpContext = http, Controller = new ControladorFalso() };
            new ProyectoActivoAttribute().OnActionExecuting(ctx);
            var par = (ProjectActionResult)((JsonResult)ctx.Result).Data;
            Assert.IsFalse(par.Success);
            Assert.AreEqual(ProyectoActivoAttribute.MensajeSinProyecto, par.ActionMessage);
            Assert.AreEqual(ProyectoActivoAttribute.MensajeSinProyecto, par.ErrorMessage);
        }

        // ======================= P5. Datos de usuario en los dialogos HTML =======================

        // Nombre de proyecto con HTML: ningun mensaje (que formSubmit pinta como HTML) lo lleva sin codificar.
        [TestMethod, TestCategory("BD")]
        public void P5_ProyectoConNombreHtml_LosMensajesNoLoPintanCrudo()
        {
            try
            {
                int p = CrearProyecto(Xss);
                int otro = CrearProyecto(Xss);
                var s = SesionDe(p);
                var mensajes = new List<ProjectActionResult>();
                mensajes.Add(Par(Con(new ProyectoPrueba(), p, new HttpContextFalso(s)).Cargar(p)));
                mensajes.Add(Par(Con(new ProyectoPrueba(), p, new HttpContextFalso(s)).DatosGenerales(p, new Proyecto { nombre = Xss + "2", cliente = Xss })));
                var copia = Par(Con(new ProyectoPrueba(), p, new HttpContextFalso(s)).Copiar(p));
                mensajes.Add(copia);
                mensajes.Add(Par(Con(new ProyectoPrueba(), p, new HttpContextFalso(s)).Eliminar(otro)));
                foreach (var m in mensajes)
                {
                    Assert.IsTrue(m.Success, m.ErrorMessage);
                    Assert.IsFalse((m.ActionMessage ?? "").Contains("<img") || (m.ErrorMessage ?? "").Contains("<img"), m.ActionMessage);
                }
                // (DatosGenerales acaba de renombrar el proyecto a nombre + "2").
                StringAssert.Contains(copia.ActionMessage, "&lt;img src=x onerror=alert(1)&gt;2_copia");
            }
            finally { Limpiar(); }
        }

        // Importacion del maestro: excepcion con HTML en el mensaje -> texto fijo (el detalle va a la traza).
        [TestMethod, TestCategory("BD")]
        public void P5_ImportarMaestro_ExcepcionConHtml_MensajeFijo()
        {
            try
            {
                int p = CrearProyecto();
                using (var c = Con(new ArticuloController(), p))
                {
                    var r = c.Importar(new FicheroFalso("maestro.xlsx", lanzarAlLeer: new InvalidOperationException("<b>fallo</b> en C:\\ruta")));
                    Assert.AreEqual(false, Propiedad(r, "success"));
                    string m = (string)Propiedad(r, "message");
                    Assert.AreEqual(ArticuloController.MensajeErrorImportar, m);
                    Assert.IsFalse(m.Contains("<b>") || m.Contains("C:\\"), m);
                }
            }
            finally { Limpiar(); }
        }

        // Importacion del RowData: excepcion con HTML al guardar el fichero -> texto fijo.
        [TestMethod, TestCategory("BD")]
        public void P5_ImportarRowData_ExcepcionConHtml_MensajeFijo()
        {
            try
            {
                int p = CrearProyecto();
                var http = new HttpContextFalso(SesionDe(p));
                using (var c = Con(new RowDataController(), p, http))
                {
                    var r = c.Importar(new FicheroFalso("datos.csv", lanzarAlGuardar: new IOException("<b>disco</b> lleno en C:\\ruta")));
                    Assert.AreEqual(false, Propiedad(r, "success"));
                    string m = (string)Propiedad(r, "message");
                    Assert.AreEqual(RowDataController.MensajeErrorImportar, m);
                    Assert.IsFalse(m.Contains("<b>") || m.Contains("C:\\"), m);
                }
            }
            finally
            {
                Limpiar();
                string carpeta = new ServidorFalso().MapPath("");
                if (Directory.Exists(carpeta)) Directory.Delete(carpeta, true);
            }
        }

        // Error de validacion de una importacion que cita un valor del fichero con HTML: el servidor lo devuelve como
        // TEXTO en el JSON (no codificado: la vista lo pinta con .text() o lo escapa con escaparHtml en la alerta).
        [TestMethod, TestCategory("BD")]
        public void P5_ErrorDeImportacionConHtml_SeDevuelveComoTextoYLaVistaLoEscapa()
        {
            try
            {
                int p = CrearProyecto();
                Articulo(p, "A1", "a1");
                var r = AyudaImport.ImportarCsv(p, "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;A1;<b>3</b>\r\n");
                StringAssert.StartsWith(r.Status, "Error: ");
                StringAssert.Contains(r.Status, "<b>3</b>");
                string vista = Leer(@"Views\RowData\Datos.cshtml");
                StringAssert.Contains(vista, "showAlert('error', 'Importación', escaparHtml(mensaje).replace(/\\r?\\n/g, '<br/>'), 'Aceptar');");
                StringAssert.Contains(vista, "$('#statusMessage').text(mensaje);");
                string articulo = Leer(@"Views\Articulo\Index.cshtml");
                StringAssert.Contains(articulo, "showAlert('error', 'Importación', escaparHtml(mensaje).replace(/\\r?\\n/g, '<br/>'), 'Aceptar');");
            }
            finally { Limpiar(); }
        }

        // Ningun controlador devuelve el texto de una excepcion al navegador.
        [TestMethod]
        public void P5_Controladores_NoDevuelvenExMessage()
        {
            foreach (string f in Directory.GetFiles(RutaWeb("Controllers"), "*.cs"))
            {
                string fuente = File.ReadAllText(f);
                var m = Regex.Matches(fuente, @"^(?!\s*//).*\b(e|ex)\.Message\b.*$", RegexOptions.Multiline);
                Assert.AreEqual(0, m.Count, Path.GetFileName(f) + ": " + string.Join(" / ", m.Cast<Match>().Select(x => x.Value.Trim())));
            }
        }

        // Los errores de validacion (pueden citar el valor tecleado) se escapan antes de pintarlos en los dialogos.
        [TestMethod]
        public void P5_DpiCommon_EscapaLosErroresDeValidacion()
        {
            string js = Leer(@"Scripts\DPI\DPI-common.js");
            int total = Regex.Matches(js, @"Errors\[i\]\.Value").Count;
            Assert.IsTrue(total >= 4);
            Assert.AreEqual(total, Regex.Matches(js, @"escaparHtml\(response\.Errors\[i\]\.Value\)").Count, "todas las apariciones escapadas");
            // Los fallos de la peticion muestran el mensaje del servidor (p. ej. sesion de seguridad caducada), escapado.
            Assert.AreEqual(0, Regex.Matches(js, @"^(?!\s*//).*setContent\('Ocurri&oacute; alg&uacute;n error\.?'\)", RegexOptions.Multiline).Count);
            Assert.IsTrue(Regex.Matches(js, @"setContent\(escaparHtml\(mensajeDeRespuesta\(m\.responseJSON, 'Ocurrió algún error\.'\)\)\)").Count >= 4);
        }

        [TestMethod]
        public void P5_SelectorDeFichero_PintaElNombreComoTexto()
        {
            string js = Leer(@"Scripts\DPI\jquery.custom-file-input.js");
            Assert.IsFalse(Regex.IsMatch(js, @"\.html\(\s*fileName\s*\)"));
            StringAssert.Matches(js, new Regex(@"\.text\(\s*fileName\s*\)"));
        }

        // ======================= P6. Antiforgery (CSRF) =======================

        private static readonly Type[] ControladoresDeDatos =
        {
            typeof(ArticuloController), typeof(RowDataController), typeof(WarehouseController), typeof(ParametrosController), typeof(ProyectoController)
        };

        private static IEnumerable<MethodInfo> AccionesPost(Type t)
        {
            return t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => typeof(Controller).IsAssignableFrom(m.DeclaringType) && m.DeclaringType != typeof(Controller)
                            && !m.IsSpecialName && !m.IsDefined(typeof(NonActionAttribute), true)
                            && m.IsDefined(typeof(HttpPostAttribute), true));
        }

        [TestMethod]
        public void P6_ControladoresDeDatos_TienenElFiltroAntiforgery()
        {
            foreach (var t in ControladoresDeDatos)
            {
                Assert.IsTrue(t.IsDefined(typeof(ValidarAntiForgeryTokenAjaxAttribute), true), t.Name + " sin el filtro");
                Assert.IsTrue(AccionesPost(t).Any(), t.Name + " sin acciones POST");
            }
            // Las acciones que cambian el estado del algoritmo solo aceptan POST (el filtro no valida GET).
            foreach (var n in new[] { "DetenerOptimizacion", "PauseOptimization", "ResumeOptimization", "OptimizeWarehouse",
                                      "ActualizarTablaPedidos", "ActualizarVentasLineas", "ActualizarRelacionesProductos", "ActualizarIndicadores" })
                Assert.IsTrue(typeof(WarehouseController).GetMethod(n).IsDefined(typeof(HttpPostAttribute), true), n + " sin [HttpPost]");
            Assert.IsTrue(typeof(RowDataController).GetMethod("DetenerImportacion").IsDefined(typeof(HttpPostAttribute), true));
            // Una sola validacion: sin el [ValidateAntiForgeryToken] redundante en los controladores con el filtro.
            foreach (var t in ControladoresDeDatos)
                foreach (var m in t.GetMethods())
                    Assert.IsFalse(m.IsDefined(typeof(ValidateAntiForgeryTokenAttribute), true), t.Name + "." + m.Name);
        }

        // Todas las acciones POST de los controladores de datos, por el pipeline real de MVC (ControllerActionInvoker:
        // [Authorize], el filtro y [ProyectoActivo]), con usuario autenticado y SIN token: 403 con el mensaje JSON y
        // sin ejecutar la accion (ni el filtro de proyecto activo, que responderia 200 «Seleccione un proyecto»).
        [TestMethod]
        public void P6_PostSinToken_CadaAccion_403YNoSeEjecuta()
        {
            var probadas = new List<string>();
            foreach (var t in ControladoresDeDatos)
            {
                foreach (var nombre in AccionesPost(t).Select(m => m.Name).Distinct())
                {
                    var c = (Controller)Activator.CreateInstance(t);
                    var resp = Invocar(c, nombre, "POST", ajax: true, usuario: Autenticado());
                    Assert.AreEqual(403, resp.StatusCode, t.Name + "." + nombre + ": " + resp.Cuerpo);
                    Assert.IsTrue(resp.TrySkipIisCustomErrors);
                    StringAssert.Contains(resp.Cuerpo, "\"Success\":false", t.Name + "." + nombre);
                    StringAssert.Contains(resp.Cuerpo, "La sesión de seguridad ha caducado. Recargue la página.", t.Name + "." + nombre);
                    probadas.Add(t.Name + "." + nombre);
                    c.Dispose();
                }
            }
            Assert.IsTrue(probadas.Count >= 18, string.Join(", ", probadas));
            Console.WriteLine(string.Join(Environment.NewLine, probadas));
        }

        // POST no AJAX sin token: 403 sin cuerpo JSON ni detalles.
        [TestMethod]
        public void P6_PostNoAjaxSinToken_403()
        {
            var resp = Invocar(new ProyectoController(), "Eliminar", "POST", ajax: false, usuario: Autenticado());
            Assert.AreEqual(403, resp.StatusCode);
            Assert.IsFalse(resp.Cuerpo.Contains("{"), resp.Cuerpo);
        }

        // GET sin token: el filtro no actua (aqui responde el filtro de proyecto activo: no hay proyecto abierto).
        [TestMethod]
        public void P6_GetSinToken_NoSeValida()
        {
            var resp = Invocar(new ParametrosController(), "Index", "GET", ajax: true, usuario: Autenticado());
            Assert.AreEqual(200, resp.StatusCode, resp.Cuerpo);
            StringAssert.Contains(resp.Cuerpo, ProyectoActivoAttribute.MensajeSinProyecto);
        }

        // Orden de los filtros: [Authorize] va antes; sin autenticar, un POST sin token recibe 401 (el inicio de sesion).
        [TestMethod]
        public void P6_SinAutenticar_AuthorizeActuaAntes()
        {
            var anonimo = new GenericPrincipal(new GenericIdentity(""), new string[0]);
            var resp = Invocar(new ProyectoController(), "Eliminar", "POST", ajax: true, usuario: anonimo);
            Assert.AreEqual(401, resp.StatusCode, resp.Cuerpo);
            var filtro = new ValidarAntiForgeryTokenAjaxAttribute();
            Assert.IsTrue(filtro.Order > new AuthorizeAttribute().Order, "el filtro se ordena despues de [Authorize]");
        }

        // ---- El filtro con un doble de la validacion ----

        private static AuthorizationContext ContextoFiltro(PeticionFalsa peticion)
        {
            var http = new HttpContextFalso(new SesionFalsa(), peticion);
            var c = new ControladorFalso();
            var cc = new ControllerContext(http, new RouteData(), c);
            var cd = new ReflectedControllerDescriptor(typeof(ControladorFalso));
            var ad = new ReflectedActionDescriptor(typeof(ControladorFalso).GetMethod("Accion"), "Accion", cd);
            return new AuthorizationContext(cc, ad);
        }

        private static PeticionFalsa Post(string cookie = "C", string cabecera = null, string formulario = null, bool ajax = true, string nombreCabecera = "RequestVerificationToken")
        {
            var p = new PeticionFalsa { Metodo = "POST" };
            if (ajax) p.Headers["X-Requested-With"] = "XMLHttpRequest";
            if (cookie != null) p.Cookies.Add(new HttpCookie(AntiForgeryConfig.CookieName, cookie));
            if (cabecera != null) p.Headers[nombreCabecera] = cabecera;
            if (formulario != null) p.Form["__RequestVerificationToken"] = formulario;
            return p;
        }

        [TestMethod]
        public void P6_Filtro_TokenEnCabecera_Pasa()
        {
            foreach (var cab in new[] { "RequestVerificationToken", "__RequestVerificationToken" })
            {
                var f = new FiltroPrueba();
                var ctx = ContextoFiltro(Post(cabecera: "T", nombreCabecera: cab));
                f.OnAuthorization(ctx);
                Assert.IsNull(ctx.Result, cab);
                Assert.AreEqual("C|T", string.Join(";", f.Llamadas), cab);
            }
        }

        [TestMethod]
        public void P6_Filtro_TokenEnFormulario_Pasa()
        {
            var f = new FiltroPrueba();
            var ctx = ContextoFiltro(Post(formulario: "F", ajax: false));
            f.OnAuthorization(ctx);
            Assert.IsNull(ctx.Result);
            Assert.AreEqual("C|F", string.Join(";", f.Llamadas));
        }

        [TestMethod]
        public void P6_Filtro_TokenNoValido_403SinDetalles()
        {
            var f = new FiltroPrueba { Lanzar = new HttpAntiForgeryException("detalle-interno-secreto") };
            var ctx = ContextoFiltro(Post(cabecera: "MANIPULADO"));
            f.OnAuthorization(ctx);
            Assert.IsNotNull(ctx.Result);
            var resp = new RespuestaFalsa();
            ctx.Result.ExecuteResult(new ControllerContext(new HttpContextFalso(new SesionFalsa(), (PeticionFalsa)ctx.HttpContext.Request, resp), new RouteData(), new ControladorFalso()));
            Assert.AreEqual(403, resp.StatusCode);
            Assert.IsTrue(resp.TrySkipIisCustomErrors);
            StringAssert.Contains(resp.ContentType, "application/json");
            Assert.IsFalse(resp.Cuerpo.Contains("secreto"), resp.Cuerpo);
            var par = (ProjectActionResult)((JsonResult)ctx.Result).Data;
            Assert.IsFalse(par.Success);
            Assert.AreEqual(ValidarAntiForgeryTokenAjaxAttribute.MensajeCaducada, par.ErrorMessage);
            Assert.AreEqual(ValidarAntiForgeryTokenAjaxAttribute.MensajeCaducada, par.ActionMessage);
            Assert.AreEqual("error", par.ActionType);
        }

        [TestMethod]
        public void P6_Filtro_SinCookieOSinToken_403SinLlamarALaValidacion()
        {
            foreach (var peticion in new[] { Post(cookie: null, cabecera: "T"), Post(), Post(cookie: "", cabecera: "") })
            {
                var f = new FiltroPrueba();
                var ctx = ContextoFiltro(peticion);
                f.OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result);
                Assert.AreEqual(0, f.Llamadas.Count);
            }
        }

        [TestMethod]
        public void P6_Filtro_GetHeadOptions_NoValida()
        {
            foreach (var metodo in new[] { "GET", "HEAD", "OPTIONS" })
            {
                var f = new FiltroPrueba { Lanzar = new HttpAntiForgeryException("x") };
                var ctx = ContextoFiltro(new PeticionFalsa { Metodo = metodo });
                f.OnAuthorization(ctx);
                Assert.IsNull(ctx.Result, metodo);
                Assert.AreEqual(0, f.Llamadas.Count, metodo);
            }
            foreach (var metodo in new[] { "PUT", "DELETE", "PATCH" })
            {
                var f = new FiltroPrueba();
                var p = Post(cabecera: null);
                p.Metodo = metodo;
                var ctx = ContextoFiltro(p);
                f.OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result, metodo + " sin token");
            }
        }

        [TestMethod]
        public void P6_Filtro_NoAjax_403SinJson()
        {
            var f = new FiltroPrueba { Lanzar = new HttpAntiForgeryException("x") };
            var ctx = ContextoFiltro(Post(formulario: "F", ajax: false));
            f.OnAuthorization(ctx);
            var r = ctx.Result as HttpStatusCodeResult;
            Assert.IsNotNull(r);
            Assert.AreEqual(403, r.StatusCode);
        }

        // ---- El filtro con la validacion REAL de System.Web.Helpers.AntiForgery (tokens generados en un contexto
        // de System.Web simulado: HttpContext.Current con el usuario autenticado) ----

        [TestMethod]
        public void P6_FiltroReal_TokensValidos_EnCabeceraYEnFormulario_Pasan_YManipulados403()
        {
            ConContextoReal(Autenticado(), () =>
            {
                string cookie, formulario;
                AntiForgery.GetTokens(null, out cookie, out formulario);
                Assert.IsFalse(string.IsNullOrEmpty(cookie) || string.IsNullOrEmpty(formulario));

                var ctx = ContextoFiltro(Post(cookie: cookie, cabecera: formulario));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNull(ctx.Result, "cabecera valida");

                ctx = ContextoFiltro(Post(cookie: cookie, formulario: formulario, ajax: false));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNull(ctx.Result, "formulario valido");

                // Token del formulario manipulado (un caracter cambiado).
                char[] mal = formulario.ToCharArray();
                mal[mal.Length / 2] = mal[mal.Length / 2] == 'A' ? 'B' : 'A';
                ctx = ContextoFiltro(Post(cookie: cookie, cabecera: new string(mal)));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result, "token manipulado");

                // Pareja de otra "sesion": cookie de una generacion y token de otra.
                string cookie2, formulario2;
                AntiForgery.GetTokens(null, out cookie2, out formulario2);
                ctx = ContextoFiltro(Post(cookie: cookie, cabecera: formulario2));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result, "cookie y token que no forman pareja");

                // Texto que no es un token.
                ctx = ContextoFiltro(Post(cookie: cookie, cabecera: "no-es-un-token"));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result, "basura");
            });
        }

        // Token emitido para otro usuario: no vale.
        [TestMethod]
        public void P6_FiltroReal_TokenDeOtroUsuario_403()
        {
            string cookie = null, formulario = null;
            ConContextoReal(Autenticado("otro-usuario"), () => AntiForgery.GetTokens(null, out cookie, out formulario));
            ConContextoReal(Autenticado(), () =>
            {
                var ctx = ContextoFiltro(Post(cookie: cookie, cabecera: formulario));
                new ValidarAntiForgeryTokenAjaxAttribute().OnAuthorization(ctx);
                Assert.IsNotNull(ctx.Result);
            });
        }

        // ---- Cliente ----

        [TestMethod]
        public void P6_Layout_EmiteElTokenEnUnFormularioOculto()
        {
            string layout = Leer(@"Views\Shared\_Layout.cshtml");
            Assert.AreEqual(1, Regex.Matches(layout, @"@Html\.AntiForgeryToken\(\)").Count);
            StringAssert.Matches(layout, new Regex(@"<form id=""formAntiForgeryDPI""[^>]*style=""display:none""[^>]*>\s*@Html\.AntiForgeryToken\(\)\s*</form>"));
        }

        [TestMethod]
        public void P6_DpiCommon_AnadeLaCabeceraATodasLasPeticionesAjax()
        {
            string js = Leer(@"Scripts\DPI\DPI-common.js");
            StringAssert.Contains(js, "$.ajaxPrefilter(function (opciones, opcionesOriginales, xhr) {");
            StringAssert.Contains(js, "xhr.setRequestHeader('RequestVerificationToken', token);");
            StringAssert.Contains(js, "#formAntiForgeryDPI input[name=\"__RequestVerificationToken\"]");
            StringAssert.Matches(js, new Regex(@"/\^\(GET\|HEAD\|OPTIONS\|TRACE\)\$/i"));
            StringAssert.Contains(js, "esMismoOrigen(opciones.url)");
            // Sin peticiones fuera de jQuery que se salten la cabecera.
            foreach (string f in Directory.GetFiles(RutaWeb(@"Scripts\DPI"), "*.js").Concat(Directory.GetFiles(RutaWeb("Views"), "*.cshtml", SearchOption.AllDirectories)))
            {
                string t = File.ReadAllText(f);
                Assert.IsFalse(Regex.IsMatch(t, @"\bfetch\(|new XMLHttpRequest\b"), f);
            }
        }

        // ---------- Pipeline de MVC ----------

        private static RespuestaFalsa Invocar(Controller c, string accion, string metodo, bool ajax, IPrincipal usuario)
        {
            var peticion = new PeticionFalsa { Metodo = metodo };
            if (ajax) peticion.Headers["X-Requested-With"] = "XMLHttpRequest";
            var resp = new RespuestaFalsa();
            var http = new HttpContextFalso(new SesionFalsa(), peticion, resp) { User = usuario };
            var rd = new RouteData();
            rd.Values["controller"] = c.GetType().Name.Replace("Controller", "");
            rd.Values["action"] = accion;
            c.ControllerContext = new ControllerContext(new RequestContext(http, rd), c);
            var anterior = HttpContext.Current;
            try
            {
                HttpContext.Current = new HttpContext(new HttpRequest("", "http://localhost/DPI/", ""), new HttpResponse(new StringWriter())) { User = usuario };
                Assert.IsTrue(new ControllerActionInvoker().InvokeAction(c.ControllerContext, accion), "accion no encontrada: " + accion);
            }
            finally { HttpContext.Current = anterior; }
            return resp;
        }

        private static IPrincipal Autenticado(string id = Yo)
        {
            var identidad = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, id),
                new Claim(ClaimTypes.Name, id),
                new Claim("http://schemas.microsoft.com/accesscontrolservice/2010/07/claims/identityprovider", "ASP.NET Identity")
            }, "Prueba");
            return new ClaimsPrincipal(identidad);
        }

        private static void ConContextoReal(IPrincipal usuario, Action accion)
        {
            var anterior = HttpContext.Current;
            try
            {
                HttpContext.Current = new HttpContext(new HttpRequest("", "http://localhost/DPI/", ""), new HttpResponse(new StringWriter())) { User = usuario };
                accion();
            }
            finally { HttpContext.Current = anterior; }
        }

        // ---------- Dobles hechos a mano ----------

        private class FiltroPrueba : ValidarAntiForgeryTokenAjaxAttribute
        {
            public readonly List<string> Llamadas = new List<string>();
            public Exception Lanzar;
            protected override void ValidarTokens(string tokenCookie, string tokenFormulario)
            {
                Llamadas.Add(tokenCookie + "|" + tokenFormulario);
                if (Lanzar != null) throw Lanzar;
            }
        }

        private class ProyectoPrueba : ProyectoController
        {
            protected override bool PerteneceALaEmpresa(string idPropietario, string idUsuario) { return idPropietario == idUsuario; }
            protected override IEnumerable<string> IdsEmpresa(string idUsuario) { return new[] { idUsuario }; }
        }

        private class FicheroFalso : HttpPostedFileBase
        {
            private readonly string nombre;
            private readonly Exception alLeer, alGuardar;
            public FicheroFalso(string nombre, Exception lanzarAlLeer = null, Exception lanzarAlGuardar = null)
            {
                this.nombre = nombre; alLeer = lanzarAlLeer; alGuardar = lanzarAlGuardar;
            }
            public override string FileName { get { return nombre; } }
            public override int ContentLength { get { return 10; } }
            public override Stream InputStream { get { return new FlujoQueFalla(alLeer ?? new InvalidOperationException("sin datos")); } }
            public override void SaveAs(string filename) { if (alGuardar != null) throw alGuardar; }
        }

        private class FlujoQueFalla : MemoryStream
        {
            private readonly Exception error;
            public FlujoQueFalla(Exception e) { error = e; }
            public override int Read(byte[] buffer, int offset, int count) { throw error; }
        }

        private class SesionFalsa : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> valores = new Dictionary<string, object>();
            public override object this[string name]
            {
                get { object v; return valores.TryGetValue(name, out v) ? v : null; }
                set { valores[name] = value; }
            }
            public override bool IsReadOnly { get { return false; } }
        }

        private class PeticionFalsa : HttpRequestBase
        {
            private readonly NameValueCollection cabeceras = new NameValueCollection();
            private readonly NameValueCollection formulario = new NameValueCollection();
            private readonly NameValueCollection consulta = new NameValueCollection();
            private readonly HttpCookieCollection cookies = new HttpCookieCollection();
            public string Metodo = "GET";
            public override string HttpMethod { get { return Metodo; } }
            public override NameValueCollection Headers { get { return cabeceras; } }
            public override NameValueCollection Form { get { return formulario; } }
            public override NameValueCollection QueryString { get { return consulta; } }
            public override HttpCookieCollection Cookies { get { return cookies; } }
            public override string this[string key] { get { return consulta[key] ?? formulario[key] ?? cookies[key]?.Value ?? cabeceras[key]; } }
            public override void ValidateInput() { }
            public override string RawUrl { get { return "/DPI/"; } }
            public override string AppRelativeCurrentExecutionFilePath { get { return "~/"; } }
            public override string PathInfo { get { return ""; } }
            public override string ApplicationPath { get { return "/DPI"; } }
        }

        private class CacheFalsa : HttpCachePolicyBase
        {
            public override void SetProxyMaxAge(TimeSpan delta) { }
            public override void AddValidationCallback(HttpCacheValidateHandler handler, object data) { }
        }

        private class RespuestaFalsa : HttpResponseBase
        {
            private readonly StringWriter salida = new StringWriter();
            private readonly HttpCachePolicyBase cache = new CacheFalsa();
            public override int StatusCode { get; set; } = 200;
            public override string StatusDescription { get; set; }
            public override string ContentType { get; set; }
            public override Encoding ContentEncoding { get; set; }
            public override bool TrySkipIisCustomErrors { get; set; }
            public override TextWriter Output { get { return salida; } set { } }
            public override void Write(string s) { salida.Write(s); }
            public override HttpCachePolicyBase Cache { get { return cache; } }
            public override bool SuppressFormsAuthenticationRedirect { get; set; }
            public string Cuerpo { get { return salida.ToString(); } }
        }

        private class ServidorFalso : HttpServerUtilityBase
        {
            public override string MapPath(string path)
            {
                return Path.Combine(Path.GetTempPath(), "dpi_pend_import");
            }
        }

        private class HttpContextFalso : HttpContextBase
        {
            private readonly HttpSessionStateBase sesion;
            private readonly PeticionFalsa peticion;
            private readonly HttpResponseBase respuesta;
            private readonly IDictionary items = new Hashtable();
            private readonly HttpServerUtilityBase servidor = new ServidorFalso();
            public HttpContextFalso(HttpSessionStateBase s, PeticionFalsa p = null, HttpResponseBase r = null)
            {
                sesion = s; peticion = p ?? new PeticionFalsa(); respuesta = r ?? new RespuestaFalsa();
            }
            public PeticionFalsa Peticion { get { return peticion; } }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override HttpResponseBase Response { get { return respuesta; } }
            public override IDictionary Items { get { return items; } }
            public override HttpServerUtilityBase Server { get { return servidor; } }
            public override IPrincipal User { get; set; }
        }

        public class ControladorFalso : Controller
        {
            [HttpPost]
            public ActionResult Accion() { return Content("ok"); }
        }
    }
}
