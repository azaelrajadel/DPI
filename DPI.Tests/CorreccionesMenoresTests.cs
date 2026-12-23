using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Defectos menores de pantalla/servidor (Tarea D): ids de la pantalla Actualizar, errores de RenderTableRows,
    // errores HTTP reales de UbicacionesXLS y aviso de lineas de RowData descartadas al actualizar Pedidos.
    [TestClass]
    public class CorreccionesMenoresTests
    {
        private const string Carpeta = @"C:\Users\Public\dpi_test_corr";

        private static string RutaWeb(string relativa)
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI", relativa));
        }

        private static string Leer(string relativa)
        {
            return File.ReadAllText(RutaWeb(relativa));
        }

        private static List<string> Coincidencias(string texto, string patron)
        {
            return Regex.Matches(texto, patron).Cast<Match>().Select(m => m.Groups[1].Value).ToList();
        }

        [ClassCleanup]
        public static void Limpiar()
        {
            try { if (Directory.Exists(Carpeta)) Directory.Delete(Carpeta, true); }
            catch (IOException) { }
        }

        // ---------- D1: Actualizar.cshtml ----------

        [TestMethod]
        public void Actualizar_IdsDeLaTablaYDelScriptCoinciden()
        {
            string vista = Leer(@"Views\Warehouse\Actualizar.cshtml");
            List<string> celdas = Coincidencias(vista, @"<td[^>]*\bid=""(tab\w+)""");
            List<string> tareas = Coincidencias(vista, @"\{\s*id:\s*""(tab\w+)""");
            List<string> usados = Coincidencias(vista, @"\$\(""#(tab\w+)""\)");

            CollectionAssert.AreEqual(new[] { "tabPedidos", "tabArticulos", "tabRelaciones", "tabIndicadores" }, celdas, "filas de la tabla");
            CollectionAssert.AreEqual(celdas, tareas, "cada tarea del script debe pintar su fila (mismo id y orden)");
            Assert.IsTrue(usados.Count > 0);
            foreach (string id in usados) CollectionAssert.Contains(celdas, id, "el script usa un id que no existe en la tabla: " + id);
        }

        // ---------- D2: RowDataController.RenderTableRows ----------

        [TestMethod]
        public void RenderTableRows_ErrorDeMemoria_JsonConMensajeYAllowGet()
        {
            var r = RowDataController.ErrorAlCargarFilas(new OutOfMemoryException());
            Assert.AreEqual(JsonRequestBehavior.AllowGet, r.JsonRequestBehavior);
            Assert.AreEqual(false, Propiedad(r, "success"));
            Assert.AreEqual("Se ha alcanzado el límite de memoria. No se pueden cargar más filas.", Propiedad(r, "message"));
        }

        [TestMethod, TestCategory("BD")]
        public void RenderTableRows_ErrorInesperado_JsonConMensajeYAllowGet()
        {
            // Indice de inicio fuera de la matriz: la carga falla y se responde con el mensaje (antes, 500 por Json sin
            // AllowGet). (Un proyecto sin Parametros ya no falla: se usan los parametros por defecto.)
            int p = AyudaImport.CrearProyecto();
            try
            {
                AyudaImport.CrearArticulo(p, "A1");
                JsonResult r;
                using (var c = new RowDataController())
                {
                    c.ControllerContext = new ControllerContext(new HttpContextFalso(Sesion(p)), new RouteData(), c);
                    r = c.RenderTableRows(-1, 50) as JsonResult;
                }
                Assert.IsNotNull(r, "se esperaba JsonResult");
                Assert.AreEqual(JsonRequestBehavior.AllowGet, r.JsonRequestBehavior);
                Assert.AreEqual(false, Propiedad(r, "success"));
                Assert.AreEqual("Ocurrió un error inesperado al cargar las filas.", Propiedad(r, "message"));
                Assert.AreEqual("Ocurrió un error inesperado al cargar las filas.", Propiedad(RowDataController.ErrorAlCargarFilas(new InvalidOperationException("x")), "message"));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        [TestMethod]
        public void Relaciones_MuestraElMensajeDelServidorComoTexto()
        {
            string vista = Leer(@"Views\RowData\Relaciones.cshtml");
            // Respuesta de error en minusculas (controlador) o PascalCase (filtro de proyecto activo).
            StringAssert.Contains(vista, "data.success === false");
            StringAssert.Contains(vista, "data.Success === false");
            StringAssert.Contains(vista, "return mensajeDeRespuesta(respuesta, \"Ocurrió un error al cargar los datos.\");");
            // En la rama de exito, la respuesta de error se comprueba ANTES de pintar filas, se muestra con .text()
            // y se deja de cargar (return: no se pide el siguiente lote).
            Match error = Regex.Match(vista, @"if \(esRespuestaDeError\(data\)\) \{\s*\$\('#errorMessage'\)\.text\(mensajeErrorFilas\(data\)\)\.show\(\);\s*\$\('#loadingPanel'\)\.hide\(\);\s*return;\s*\}");
            Assert.IsTrue(error.Success, "rama de error de la respuesta");
            int pintar = vista.IndexOf("$('#tableBody').append(data)", StringComparison.Ordinal);
            Assert.IsTrue(pintar > error.Index, "la comprobacion va antes de pintar las filas");
            StringAssert.Matches(vista, new Regex(@"error: function \(xhr\) \{\s*\$\('#errorMessage'\)\.text\(mensajeErrorFilas\(xhr && xhr\.responseJSON\)\)"));
            Assert.IsFalse(Regex.IsMatch(vista, @"#errorMessage'\)\.html\("), "el mensaje se muestra como texto");
        }

        // ---------- D3: WarehouseController.UbicacionesXLS ----------

        // Ejecuta una accion de un WarehouseController de prueba y lo libera.
        private static ActionResult ConAlmacen(int idProyecto, string rutaPlantilla, Func<WarehouseController, ActionResult> accion)
        {
            using (var c = new WarehouseController())
            {
                c.ControllerContext = new ControllerContext(new HttpContextFalso(Sesion(idProyecto), rutaPlantilla), new RouteData(), c);
                return accion(c);
            }
        }

        [TestMethod, TestCategory("BD")]
        public void UbicacionesXLS_SinPlantilla_Error404()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                var r = ConAlmacen(p, Path.Combine(Carpeta, "no-existe.xlsx"), c => c.UbicacionesXLS()) as HttpStatusCodeResult;
                Assert.IsNotNull(r, "se esperaba un codigo HTTP de error");
                Assert.AreEqual(404, r.StatusCode);
                Assert.IsFalse(string.IsNullOrEmpty(r.StatusDescription));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        [TestMethod, TestCategory("BD")]
        public void UbicacionesXLS_PlantillaNoValida_Error500()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                Directory.CreateDirectory(Carpeta);
                string plantilla = Path.Combine(Carpeta, "mala.xlsx");
                File.WriteAllText(plantilla, "esto no es un libro");
                var r = ConAlmacen(p, plantilla, c => c.UbicacionesXLS()) as HttpStatusCodeResult;
                Assert.IsNotNull(r, "se esperaba un codigo HTTP de error");
                Assert.AreEqual(500, r.StatusCode);
                // Texto fijo ASCII: sin el mensaje de la excepcion (rutas, SQL, caracteres no ASCII).
                Assert.AreEqual("Error al generar el archivo Excel.", r.StatusDescription);
            }
            finally { AyudaImport.EliminarProyecto(p); Limpiar(); }
        }

        [TestMethod]
        public void Ubicaciones_ElScriptCompruebaLaRespuestaAntesDeDescargar()
        {
            string vista = Leer(@"Views\Warehouse\Ubicaciones.cshtml");
            // La comprobacion del tipo de contenido y del blob vacio (con aviso y return) va ANTES de crear el Blob y
            // el enlace de descarga.
            Match comprobacion = Regex.Match(vista,
                @"var tipo = xhr\.getResponseHeader\('Content-Type'\) \|\| '';\s*if \(tipo\.indexOf\('spreadsheetml'\) === -1 \|\| !data \|\| data\.size === 0\) \{\s*showAlert\('error', 'Exportar a Excel', escaparHtml\(""Ocurrió un error al generar el archivo Excel\.""\), 'Aceptar'\);\s*return;\s*\}");
            Assert.IsTrue(comprobacion.Success, "comprobacion de la respuesta");
            int blob = vista.IndexOf("new Blob(", StringComparison.Ordinal);
            int enlace = vista.IndexOf("document.createElement('a')", StringComparison.Ordinal);
            Assert.IsTrue(blob > comprobacion.Index && enlace > comprobacion.Index, "la comprobacion va antes de descargar");
            Assert.IsFalse(vista.Contains(".html("), "los mensajes no se pintan como HTML");
        }

        // ---------- D4: lineas de RowData descartadas al actualizar Pedidos ----------

        [TestMethod, TestCategory("BD")]
        public void ActualizarTablaPedidos_InformaDeLasLineasDescartadas_SoloDelProyecto()
        {
            int p = AyudaImport.CrearProyecto(), otro = AyudaImport.CrearProyecto();
            try
            {
                AyudaImport.CrearArticulo(p, "A1");
                AyudaImport.CrearArticulo(p, "A2");
                AyudaImport.CrearRowData(p, "1", "A1");
                AyudaImport.CrearRowData(p, "1", "a1 ");   // cruza (sin mayusculas ni espacio final)
                AyudaImport.CrearRowData(p, "2", "A2");
                AyudaImport.CrearRowData(p, "2", "ZZ");
                AyudaImport.CrearRowData(p, "3", "ZZ");
                AyudaImport.CrearRowData(p, "3", " A1");   // no cruza (espacio inicial)
                AyudaImport.CrearArticulo(otro, "ZZ");
                for (int i = 0; i < 5; i++) AyudaImport.CrearRowData(otro, "9", "XX");

                var r = ConAlmacen(p, null, c => c.ActualizarTablaPedidos()) as JsonResult;
                Assert.IsNotNull(r);
                Assert.AreEqual(true, Propiedad(r, "success"));
                Assert.AreEqual(3, Propiedad(r, "descartadas"));
                Assert.AreEqual(2, AyudaImport.Contar("Pedido", p), "pedido 1 (A1, sumadas sus dos lineas) y pedido 2 (A2)");

                var r0 = ConAlmacen(otro, null, c => c.ActualizarTablaPedidos()) as JsonResult;
                Assert.AreEqual(5, Propiedad(r0, "descartadas"), "solo las lineas del otro proyecto");
            }
            finally { AyudaImport.EliminarProyecto(p); AyudaImport.EliminarProyecto(otro); }
        }

        [TestMethod, TestCategory("BD")]
        public void ActualizarTablaPedidos_SinDescartes_Cero()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                AyudaImport.CrearArticulo(p, "A1");
                AyudaImport.CrearRowData(p, "1", "A1");
                var r = ConAlmacen(p, null, c => c.ActualizarTablaPedidos()) as JsonResult;
                Assert.AreEqual(true, Propiedad(r, "success"));
                Assert.AreEqual(0, Propiedad(r, "descartadas"));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        // El recuento es informativo: si falla, 0 (y se registra) sin cortar la actualizacion.
        [TestMethod]
        public void ContarDescartes_SiFallaDevuelveCero()
        {
            Assert.AreEqual(7, WarehouseController.ContarDescartes(() => 7));
            Assert.AreEqual(0, WarehouseController.ContarDescartes(() => { throw new InvalidOperationException("fallo de prueba"); }));
        }

        // Si una tarea responde success:false (o falla la peticion) se oculta el spinner y se vuelve a habilitar el boton.
        [TestMethod]
        public void Actualizar_TareaConError_HabilitaElBoton()
        {
            string vista = Leer(@"Views\Warehouse\Actualizar.cshtml");
            int ramas = Regex.Matches(vista,
                @"showAlert\('error', 'Actualización de Tablas', escaparHtml\(mensajeErrorTarea\(task, [^)]*\)\), 'Aceptar'\);\s*\$\(""#spinner""\)\.hide\(\);\s*\$\(""#startButton""\)\.prop\('disabled', false\);").Count;
            Assert.AreEqual(2, ramas, "rama success:false y rama error");
        }

        [TestMethod]
        public void Actualizar_MuestraLosDescartesComoTextoEnSingularOPlural()
        {
            string vista = Leer(@"Views\Warehouse\Actualizar.cshtml");
            StringAssert.Contains(vista, "líneas de RowData se han descartado porque su código de producto no está en el Maestro de Artículos.");
            StringAssert.Contains(vista, "línea de RowData se ha descartado porque su código de producto no está en el Maestro de Artículos.");
            StringAssert.Matches(vista, new Regex(@"\$\('#avisoDescartes'\)\.text\("));
        }

        // ---------- Tope de tamano del maestro ----------

        [TestMethod]
        public void ImportarMaestro_MasDe50MB_ErrorSinLeerElFichero()
        {
            using (var c = new ArticuloController())
            {
                c.ControllerContext = new ControllerContext(new HttpContextFalso(Sesion(900000002)), new RouteData(), c);
                var r = c.Importar(new ArchivoGrande(50 * 1024 * 1024 + 1));
                Assert.AreEqual(false, Propiedad(r, "success"));
                Assert.AreEqual("El archivo supera el tamaño máximo permitido (50 MB).", Propiedad(r, "message"));
            }
        }

        // GetImportStatus devuelve el texto de estado del servidor y el progreso (en curso y al completar); con el
        // proceso detenido en el lote 1 (gancho TrasLote), sin depender del tiempo.
        [TestMethod, TestCategory("BD")]
        public void Articulo_GetImportStatus_DevuelveEstadoYProgreso()
        {
            int p = AyudaImport.CrearProyecto();
            var s = DPI.Models.Clases.IS_Articulo.Para(p);
            try
            {
                var hoja = new System.Data.DataTable("Hoja1");
                foreach (string c in new[] { "CodProd", "Descripcion", "Peso" }) hoja.Columns.Add(c, typeof(object));
                for (int i = 0; i < 12000; i++) hoja.Rows.Add("S" + i, "d", 1);
                var libro = new System.Data.DataSet();
                libro.Tables.Add(hoja);

                using (var enLote1 = new System.Threading.ManualResetEventSlim(false))
                using (var seguir = new System.Threading.ManualResetEventSlim(false))
                {
                    s.TrasLote = (lote, token) => { if (lote == 1) { enLote1.Set(); seguir.Wait(30000); } };
                    string id = s.StartImport(libro);
                    Assert.IsNotNull(id);
                    Assert.IsTrue(enLote1.Wait(60000), "la importacion no llega al lote 1");

                    ActionResult enCurso = ConArticulos(p, c => c.GetImportStatus(id));
                    Assert.AreEqual(JsonRequestBehavior.AllowGet, ((JsonResult)enCurso).JsonRequestBehavior);
                    Assert.AreEqual(true, Propiedad(enCurso, "success"));
                    Assert.AreEqual(false, Propiedad(enCurso, "isCompleted"));
                    Assert.AreEqual("En progreso (importando): 52% completado", Propiedad(enCurso, "status"));
                    Assert.AreEqual(52, Propiedad(enCurso, "progress"));

                    seguir.Set();
                    var reloj = System.Diagnostics.Stopwatch.StartNew();
                    while (s.EnCurso)
                    {
                        if (reloj.Elapsed > TimeSpan.FromSeconds(120)) Assert.Fail("la importacion no termina");
                        System.Threading.Thread.Sleep(50);
                    }

                    ActionResult fin = ConArticulos(p, c => c.GetImportStatus(id));
                    Assert.AreEqual(true, Propiedad(fin, "success"));
                    Assert.AreEqual(true, Propiedad(fin, "isCompleted"));
                    Assert.AreEqual("Completado", Propiedad(fin, "status"));
                    Assert.AreEqual(100, Propiedad(fin, "progress"));
                    Assert.AreEqual(12000, Propiedad(fin, "totalArticulos"));
                }
            }
            finally { s.TrasLote = null; AyudaImport.EliminarProyecto(p); }
        }

        private static ActionResult ConArticulos(int idProyecto, Func<ArticuloController, ActionResult> accion)
        {
            using (var c = new ArticuloController())
            {
                c.ControllerContext = new ControllerContext(new HttpContextFalso(Sesion(idProyecto)), new RouteData(), c);
                return accion(c);
            }
        }

        // ---------- Comprobaciones estaticas de las vistas de importacion ----------

        [TestMethod]
        public void Articulo_Index_TotalYAvisosComoTexto()
        {
            string vista = Leer(@"Views\Articulo\Index.cshtml");
            StringAssert.Matches(vista, new Regex(@"\$\('#lineasCount'\)\.text\(formatearEntero\("));
            Assert.IsFalse(Regex.IsMatch(vista, @"#lineasCount'\)\.val\("), "el total es un <span>: .text(), no .val()");
            StringAssert.Matches(vista, new Regex(@"\$\('<p class=""mb-0""></p>'\)\.text\(aviso\)"));
            Assert.IsFalse(Regex.IsMatch(vista, @"\.html\(aviso"), "los avisos se pintan como texto");
        }

        [TestMethod]
        public void RowData_Datos_MensajesComoTextoCanceladoYTotal()
        {
            string vista = Leer(@"Views\RowData\Datos.cshtml");
            // Error al iniciar: .text().
            StringAssert.Matches(vista, new Regex(@"function mostrarErrorInicio\(mensaje\) \{\s*\$\('#statusMessage'\)\.text\('Error: ' \+ mensaje\);"));
            Assert.IsFalse(Regex.IsMatch(vista, @"#statusMessage'\)\.html\("));
            // Cancelado: deja de sondear (sin setTimeout), limpia el importId y vuelve a mostrar la seleccion.
            Match cancelado = Regex.Match(vista, @"data\.Status === ""Cancelado""\) \{(?<cuerpo>[\s\S]*?)\} else if");
            Assert.IsTrue(cancelado.Success);
            string cuerpo = cancelado.Groups["cuerpo"].Value;
            StringAssert.Contains(cuerpo, "localStorage.removeItem('importId');");
            // terminarConError vuelve a mostrar la seleccion y avisa en la ventana de alerta.
            StringAssert.Contains(cuerpo, "terminarConError('Importación cancelada.', 'Cancelado');");
            Assert.IsFalse(cuerpo.Contains("setTimeout"));
            // El total con la misma funcion que el maestro.
            StringAssert.Contains(vista, "$('#lineasCount').text(formatearEntero(data.TotalLineas));");
            StringAssert.Contains(File.ReadAllText(RutaWeb(@"Scripts\DPI\DPI-project.js")), "function formatearEntero(");
        }

        // ---------- Utilidades y dobles hechos a mano ----------

        // Fichero subido de un tamano dado cuyo contenido no se puede leer (demuestra que no se lee a memoria).
        private class ArchivoGrande : HttpPostedFileBase
        {
            private readonly int longitud;
            public ArchivoGrande(int longitud) { this.longitud = longitud; }
            public override string FileName { get { return "grande.xlsx"; } }
            public override int ContentLength { get { return longitud; } }
            public override Stream InputStream { get { throw new InvalidOperationException("no se debe leer el fichero"); } }
        }

        private static SesionFalsa Sesion(int idProyecto)
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-ayuda";
            s["idProyecto"] = idProyecto;
            return s;
        }

        private static object Propiedad(ActionResult r, string nombre)
        {
            var json = r as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            Assert.IsNotNull(json.Data);
            var prop = json.Data.GetType().GetProperty(nombre);
            Assert.IsNotNull(prop, "falta la propiedad " + nombre);
            return prop.GetValue(json.Data);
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
            private readonly HttpServerUtilityBase servidor;
            private readonly System.Collections.IDictionary items = new System.Collections.Hashtable();
            public HttpContextFalso(HttpSessionStateBase s, string rutaMapeada = null) { sesion = s; servidor = new ServidorFalso(rutaMapeada); }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override HttpServerUtilityBase Server { get { return servidor; } }
            public override System.Collections.IDictionary Items { get { return items; } }
        }

        // Server.MapPath de cualquier ruta virtual a la ruta indicada por la prueba.
        private class ServidorFalso : HttpServerUtilityBase
        {
            private readonly string ruta;
            public ServidorFalso(string ruta) { this.ruta = ruta; }
            public override string MapPath(string path) { return ruta; }
        }
    }
}
