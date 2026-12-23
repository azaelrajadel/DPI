using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Mvc;
using DPI.Controllers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Pruebas de la ayuda (manual de usuario): HelpController, sus vistas en Views\Ayuda, el menu de la ayuda y la
    // regla de confidencialidad (las paginas no nombran elementos internos del programa). No usan la BD.
    [TestClass]
    public class HelpTests
    {
        private static readonly string[] Paginas =
        {
            "Index", "Proyectos", "Maestro", "RowData", "Importacion", "Actualizar", "Parametros",
            "DatosCalculados", "Algoritmo", "Resultados", "Variables", "Mensajes"
        };

        private static string RutaWeb(string relativa)
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI", relativa));
        }

        private static string Leer(string relativa)
        {
            string ruta = RutaWeb(relativa);
            Assert.IsTrue(File.Exists(ruta), "no se encuentra " + ruta);
            return File.ReadAllText(ruta);
        }

        // ---------- PaginaDe ----------

        [TestMethod]
        public void PaginaDe_PantallasDelPrograma()
        {
            Assert.AreEqual("Proyectos", HelpController.PaginaDe("Proyecto/Index"));
            Assert.AreEqual("Proyectos", HelpController.PaginaDe("Proyecto/Nuevo"));
            Assert.AreEqual("Proyectos", HelpController.PaginaDe("Proyecto/DatosGenerales"));
            Assert.AreEqual("Maestro", HelpController.PaginaDe("Articulo/Index"));
            Assert.AreEqual("RowData", HelpController.PaginaDe("RowData/Datos"));
            Assert.AreEqual("Actualizar", HelpController.PaginaDe("Warehouse/Actualizar"));
            Assert.AreEqual("Parametros", HelpController.PaginaDe("Parametros/Index"));
            Assert.AreEqual("DatosCalculados", HelpController.PaginaDe("Articulo/Resumen"));
            Assert.AreEqual("DatosCalculados", HelpController.PaginaDe("RowData/Relaciones"));
            Assert.AreEqual("DatosCalculados", HelpController.PaginaDe("RowData/Resumen"));
            Assert.AreEqual("Algoritmo", HelpController.PaginaDe("Warehouse/Ubicar"));
            Assert.AreEqual("Resultados", HelpController.PaginaDe("Warehouse/Ubicaciones"));
        }

        [TestMethod]
        public void PaginaDe_NoDistingueMayusculas()
        {
            Assert.AreEqual("Maestro", HelpController.PaginaDe("articulo/index"));
            Assert.AreEqual("Resultados", HelpController.PaginaDe("WAREHOUSE/UBICACIONES"));
        }

        [TestMethod]
        public void PaginaDe_OtrasPantallas_Null()
        {
            Assert.IsNull(HelpController.PaginaDe(null));
            Assert.IsNull(HelpController.PaginaDe(""));
            Assert.IsNull(HelpController.PaginaDe("DPI/Index"));
            Assert.IsNull(HelpController.PaginaDe("Account/Login"));
            Assert.IsNull(HelpController.PaginaDe("Help/Index"));
            Assert.IsNull(HelpController.PaginaDe("Warehouse/UbicacionesXLS"));
            Assert.IsNull(HelpController.PaginaDe("desconocido"));
        }

        // ---------- Pantalla ----------

        private static RedirectToRouteResult Pantalla(string origen)
        {
            var r = new HelpController().Pantalla(origen) as RedirectToRouteResult;
            Assert.IsNotNull(r, "Pantalla debe redirigir a una accion (nunca a una URL)");
            return r;
        }

        private static void AssertRedirigeA(RedirectToRouteResult r, string accion)
        {
            Assert.AreEqual(accion, r.RouteValues["action"]);
            Assert.IsFalse(r.RouteValues.ContainsKey("controller") && !"Help".Equals(r.RouteValues["controller"]),
                "no debe redirigir a otro controlador");
            Assert.IsFalse(r.RouteValues.ContainsKey("host") || r.RouteValues.ContainsKey("protocol"),
                "no debe redirigir a otro host");
        }

        [TestMethod]
        public void Pantalla_ConPagina_RedirigeASuPagina()
        {
            AssertRedirigeA(Pantalla("Articulo/Index"), "Maestro");
            AssertRedirigeA(Pantalla("RowData/Datos"), "RowData");
            AssertRedirigeA(Pantalla("Warehouse/Ubicar"), "Algoritmo");
        }

        [TestMethod]
        public void Pantalla_NullDesconocidaOExterna_RedirigeAIndex()
        {
            AssertRedirigeA(Pantalla(null), "Index");
            AssertRedirigeA(Pantalla(""), "Index");
            AssertRedirigeA(Pantalla("desconocido"), "Index");
            AssertRedirigeA(Pantalla("DPI/Index"), "Index");
            AssertRedirigeA(Pantalla("http://otro-sitio.example/robar"), "Index");
            AssertRedirigeA(Pantalla("//otro-sitio.example"), "Index");
            AssertRedirigeA(Pantalla("Maestro"), "Index");
        }

        // ---------- Paginas ----------

        [TestMethod]
        public void CadaPagina_DevuelveSuVista_YElArchivoExiste()
        {
            var c = new HelpController();
            foreach (string pagina in Paginas)
            {
                MethodInfo m = typeof(HelpController).GetMethod(pagina, Type.EmptyTypes);
                Assert.IsNotNull(m, "falta la accion " + pagina);
                var v = m.Invoke(c, null) as ViewResult;
                Assert.IsNotNull(v, pagina + " debe devolver un ViewResult");
                Assert.AreEqual("~/Views/Ayuda/" + pagina + ".cshtml", v.ViewName, pagina);
                Assert.IsTrue(File.Exists(RutaWeb(@"Views\Ayuda\" + pagina + ".cshtml")), "falta la vista de " + pagina);
            }
        }

        [TestMethod]
        public void HelpController_EsAnonimo()
        {
            Assert.IsTrue(typeof(HelpController).GetCustomAttributes(typeof(AllowAnonymousAttribute), true).Any());
            Assert.IsFalse(typeof(HelpController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Any());
        }

        [TestMethod]
        public void MenuAyuda_EnlazaATodasLasPaginas()
        {
            string menu = Leer(@"Views\Shared\_MenuAyuda.cshtml");
            foreach (string pagina in Paginas)
                StringAssert.Contains(menu, "Url.Action(\"" + pagina + "\", \"Help\")", "el menu no enlaza a " + pagina);
        }

        [TestMethod]
        public void IndiceAyuda_EnlazaATodasLasPaginas()
        {
            string indice = Leer(@"Views\Ayuda\Index.cshtml");
            foreach (string pagina in Paginas.Where(p => p != "Index"))
                StringAssert.Contains(indice, "Url.Action(\"" + pagina + "\", \"Help\")", "el indice no enlaza a " + pagina);
        }

        [TestMethod]
        public void LayoutAyuda_ViewStartYEnlaceDelPrograma()
        {
            StringAssert.Contains(Leer(@"Views\Ayuda\_ViewStart.cshtml"), "~/Views/Shared/_LayoutAyuda.cshtml");
            StringAssert.Contains(Leer(@"Views\Shared\_LayoutAyuda.cshtml"), "Html.Partial(\"_MenuAyuda\")");
            string layout = Leer(@"Views\Shared\_Layout.cshtml");
            StringAssert.Contains(layout, "Url.Action(\"Pantalla\", \"Help\"");
            StringAssert.Contains(layout, "target=\"ayudaDPI\"");
        }

        [TestMethod]
        public void HrefAyuda_ApuntaALaAyudaNueva()
        {
            foreach (string c in new[] { @"Controllers\AccountController.cs", @"Controllers\DPIController.cs" })
            {
                string texto = Leer(c);
                Assert.IsFalse(texto.Contains("~/Ayuda/index.htm"), c + " aun apunta a la ayuda antigua");
                StringAssert.Contains(texto, "ViewBag.hrefAyuda = Url.Action(\"Index\", \"Help\")", c);
            }
        }

        // ---------- Confidencialidad ----------

        // Nombres internos (BD, clases, rutas del servidor) y terminos del calculo que el manual no debe publicar.
        // Se comparan sin distinguir mayusculas. ("Algoritmo Genetico" no se prohibe: es una etiqueta visible en pantalla.)
        private static readonly string[] TerminosProhibidos =
        {
            "sp_", "dbo.", "SELECT ", "ExecuteStore", "UnidadTrabajo", "IS_Articulo", "IS_RowData",
            "GeneticAlgorithmService", "Content\\Files", "Content/Files", ".edmx",
            "CalcIncidenciaConjunta", "IndicadoresRelMixtas", "IndicadoresTop20", "vPedidos", "FormatFile",
            "BULK INSERT", "OPENROWSET", "SqlBulkCopy", "ExcelDataReader", "RelacionAnalyzer", "ActIndicadorRelMixta",
            "MaxOptimizaciones", "ABS(", "D:\\", "~/Content", "BULK", "ADMINISTER",
            "fórmula", "formula", "ponderac", "percentil", "fitness", "mutaci", "cruce", "aleatori"
        };

        private static string[] ArchivosAyuda()
        {
            string carpeta = RutaWeb(@"Views\Ayuda");
            Assert.IsTrue(Directory.Exists(carpeta), "no se encuentra " + carpeta);
            string[] vistas = Directory.GetFiles(carpeta, "*.cshtml", SearchOption.AllDirectories);
            Assert.IsTrue(vistas.Length >= Paginas.Length, "faltan vistas de ayuda");
            return vistas.Concat(new[] { RutaWeb(@"Views\Shared\_LayoutAyuda.cshtml"), RutaWeb(@"Views\Shared\_MenuAyuda.cshtml") }).ToArray();
        }

        [TestMethod]
        public void VistasAyuda_NoNombranElementosInternos()
        {
            foreach (string vista in ArchivosAyuda())
            {
                string nombre = Path.GetFileName(vista);
                string texto = File.ReadAllText(vista);
                foreach (string t in TerminosProhibidos)
                {
                    // El marco de la ayuda carga los estilos y el logo del sitio (~/Content/css, ~/Content/Images).
                    if (t == "~/Content" && nombre == "_LayoutAyuda.cshtml") continue;
                    Assert.IsFalse(texto.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0,
                        string.Format("{0} contiene el termino interno '{1}'", nombre, t));
                }
            }
        }

        // ---------- Coherencia manual <-> programa ----------

        // Mensajes clave que el manual cita literalmente: deben existir en el codigo de produccion y en el manual.
        private static readonly string[] MensajesClave =
        {
            "El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen.",
            "El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene.",
            "El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).",
            "El archivo no contiene artículos.",
            "El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).",
            "no tiene las columnas obligatorias CodProd, Descripcion y Peso.",
            "se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay ",
            "no tiene el formato dd/mm/aaaa",
            "no es un número entero",
            "el código está vacío",
            "el peso no puede ser negativo",
            "Formato de archivo no soportado.",
            "El maestro contiene códigos de artículo duplicados",
            "Se ha producido un error durante la importación.",
            "se han redondeado al entero más próximo.",
            " artículos han quedado con peso 0.",
            "validando el archivo",
            "se han descartado porque su código de producto no está en el Maestro de Artículos.",
            "Se ha alcanzado el límite de memoria. No se pueden cargar más filas.",
            "Ocurrió un error inesperado al cargar las filas.",
            "Ocurrió un error al generar el archivo Excel.",
            "Ocurrió un error al guardar los parámetros. Inténtelo de nuevo.",
            "La sesión de seguridad ha caducado. Recargue la página.",
            "No se ha podido iniciar la importación. Recargue la página e inténtelo de nuevo.",
            "No hay relaciones fuertes entre las referencias A y el resto.",
            "No se ha podido completar la tarea. Vuelva a pulsar «Iniciar Actualización» para repetir la actualización; si el error se repite, consulte con el administrador.",
            "Error al pausar la optimización. Recargue la página.",
        };

        // Textos de comportamientos ya corregidos o mensajes que el programa ya no muestra.
        private static readonly string[] TextosObsoletos =
        {
            "Carga masiva", "truncar", "DBNull", "ColumnName", "cliente bcp", "Invalid file signature",
            "Error durante la importación:", "al par", "10 caracteres", "Total de líneas: -1", "nvarchar", "XXX",
            "Ocurrió un error. <em>", "Error al ejecutar la tarea", "tabPedidos", "tabIndicadores", "optimización: <em>"
        };

        private static string CodigoDeProduccion()
        {
            string raiz = RutaWeb("");
            var sb = new System.Text.StringBuilder();
            foreach (string f in Directory.GetFiles(raiz, "*.*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(raiz.Length).TrimStart('\\');
                if (!(f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))) continue;
                if (rel.StartsWith(@"Views\Ayuda\", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(@"_bak", StringComparison.OrdinalIgnoreCase)
                    || rel.StartsWith(@"obj\", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(@"bin\", StringComparison.OrdinalIgnoreCase)) continue;
                sb.AppendLine(File.ReadAllText(f));
            }
            return sb.ToString();
        }

        [TestMethod]
        public void Manual_MensajesClaveExistenEnElProgramaYEnElManual()
        {
            string codigo = CodigoDeProduccion();
            string manual = string.Concat(ArchivosAyuda().Select(File.ReadAllText));
            foreach (string m in MensajesClave)
            {
                Assert.IsTrue(codigo.Contains(m), "el programa ya no contiene el mensaje: " + m);
                Assert.IsTrue(manual.Contains(m), "el manual no cita el mensaje: " + m);
            }
        }

        [TestMethod]
        public void Manual_NoDescribeComportamientosObsoletos()
        {
            foreach (string vista in ArchivosAyuda())
            {
                string texto = File.ReadAllText(vista);
                foreach (string t in TextosObsoletos)
                    Assert.IsFalse(texto.Contains(t), string.Format("{0} contiene el texto obsoleto '{1}'", Path.GetFileName(vista), t));
            }
        }

        [TestMethod]
        public void VistasAyuda_EtiquetasDeTablaBienFormadas()
        {
            foreach (string vista in ArchivosAyuda())
            {
                string texto = File.ReadAllText(vista);
                Assert.IsFalse(texto.Contains("<th scope=\"col\"ead"), Path.GetFileName(vista) + ": etiqueta <thead> dañada");
                int abre = System.Text.RegularExpressions.Regex.Matches(texto, "<thead>").Count;
                int cierra = System.Text.RegularExpressions.Regex.Matches(texto, "</thead>").Count;
                Assert.AreEqual(cierra, abre, Path.GetFileName(vista) + ": <thead> y </thead> no cuadran");
                Assert.AreEqual(System.Text.RegularExpressions.Regex.Matches(texto, "<table").Count,
                    System.Text.RegularExpressions.Regex.Matches(texto, "</table>").Count, Path.GetFileName(vista) + ": <table> sin cerrar");
            }
        }

        [TestMethod]
        public void VistasAyuda_CadaEnlaceDeAyudaApuntaAUnaAccionExistente()
        {
            var acciones = new System.Collections.Generic.HashSet<string>(
                typeof(HelpController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(m => typeof(ActionResult).IsAssignableFrom(m.ReturnType))
                    .Select(m => m.Name),
                StringComparer.OrdinalIgnoreCase);
            var patron = new System.Text.RegularExpressions.Regex(@"Url\.Action\(\s*""([^""]+)""\s*,\s*""Help""");
            int enlaces = 0;
            foreach (string vista in ArchivosAyuda())
            {
                foreach (System.Text.RegularExpressions.Match m in patron.Matches(File.ReadAllText(vista)))
                {
                    enlaces++;
                    Assert.IsTrue(acciones.Contains(m.Groups[1].Value),
                        string.Format("{0} enlaza a la accion inexistente Help/{1}", Path.GetFileName(vista), m.Groups[1].Value));
                }
            }
            Assert.IsTrue(enlaces > Paginas.Length, "no se han encontrado enlaces de ayuda");
        }

        // ---------- Sin enlace de regreso a la aplicacion y mismo icono en el programa y en la ayuda ----------

        [TestMethod]
        public void Ayuda_NoTieneEnlaceVolverALaAplicacion()
        {
            foreach (string vista in new[] { @"Views\Shared\_LayoutAyuda.cshtml", @"Views\Shared\_MenuAyuda.cshtml" })
            {
                string texto = Leer(vista);
                StringAssert.DoesNotMatch(texto, new System.Text.RegularExpressions.Regex("Volver a la aplicaci", System.Text.RegularExpressions.RegexOptions.IgnoreCase), vista);
                StringAssert.DoesNotMatch(texto, new System.Text.RegularExpressions.Regex(@"Url\.Content\(""~/""\)"), vista + ": enlace a la raiz de la aplicacion");
            }
            foreach (string pagina in Paginas)
                StringAssert.DoesNotMatch(Leer(@"Views\Ayuda\" + pagina + ".cshtml"),
                    new System.Text.RegularExpressions.Regex("Volver a la aplicaci", System.Text.RegularExpressions.RegexOptions.IgnoreCase), pagina);
            // Sigue existiendo «Volver al índice» en el pie de las paginas.
            StringAssert.Contains(Leer(@"Views\Shared\_LayoutAyuda.cshtml"), "Volver al índice");
        }

        [TestMethod]
        public void Icono_ElProgramaYLaAyudaUsanElMismoLogoExistente()
        {
            var patron = new System.Text.RegularExpressions.Regex(@"<link[^>]*rel=""icon""[^>]*href=""([^""]+)""");
            string principal = patron.Match(Leer(@"Views\Shared\_Layout.cshtml")).Groups[1].Value;
            string ayuda = patron.Match(Leer(@"Views\Shared\_LayoutAyuda.cshtml")).Groups[1].Value;
            Assert.AreNotEqual("", principal, "el layout principal debe declarar un icono");
            Assert.AreEqual(ayuda, principal, "programa y ayuda deben usar el mismo icono");
            // Ruta relativa a la aplicacion (~/): una ruta absoluta (/Content/...) falla si la web cuelga de /DPI.
            StringAssert.StartsWith(principal, "~/");
            Assert.IsTrue(File.Exists(RutaWeb(principal.Substring(2).Replace('/', '\\'))), "no existe el fichero del icono: " + principal);
        }
    }
}
