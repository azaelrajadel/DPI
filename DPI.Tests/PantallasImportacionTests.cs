using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using DPI.Models.Clases;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Pantallas de importacion (Maestro de Articulos y RowData): errores en la ventana de alerta de la biblioteca
    // (showMessage de DPI-common.js) y barra de progreso que refleja las fases reales del servidor.
    [TestClass]
    public class PantallasImportacionTests
    {
        private static string RutaWeb(string relativa)
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI", relativa));
        }

        private static string Leer(string relativa)
        {
            return File.ReadAllText(RutaWeb(relativa));
        }

        // Codigo de la vista sin comentarios de Razor (@* *@), de bloque (/* */) ni de linea (// ...).
        private static string SinComentarios(string texto)
        {
            texto = Regex.Replace(texto, @"@\*[\s\S]*?\*@", "");
            texto = Regex.Replace(texto, @"/\*[\s\S]*?\*/", "");
            return Regex.Replace(texto, @"(?m)^\s*//.*$", "");
        }

        // Cuerpo (texto entre llaves equilibradas) de la funcion indicada.
        private static string Funcion(string texto, string nombre)
        {
            int inicio = texto.IndexOf("function " + nombre + "(", StringComparison.Ordinal);
            Assert.IsTrue(inicio >= 0, "falta la funcion " + nombre);
            int llave = texto.IndexOf('{', inicio), nivel = 0;
            for (int i = llave; i < texto.Length; i++)
            {
                if (texto[i] == '{') nivel++;
                else if (texto[i] == '}' && --nivel == 0) return texto.Substring(llave, i - llave + 1);
            }
            Assert.Fail("funcion sin cerrar: " + nombre);
            return null;
        }

        private static int Constante(string texto, string nombre)
        {
            Match m = Regex.Match(texto, @"var " + nombre + @" = (\d+);");
            Assert.IsTrue(m.Success, "falta la constante " + nombre);
            return int.Parse(m.Groups[1].Value);
        }

        // Llamada a la ventana de alerta de la biblioteca (showAlert de DPI-common.js, que pinta el contenido como HTML)
        // con el mensaje ESCAPADO (cita valores del fichero del usuario) y los saltos de linea como <br/>.
        private const string AlertaDeError = "showAlert('error', 'Importación', escaparHtml(mensaje).replace(/\\r?\\n/g, '<br/>'), 'Aceptar');";

        // ---------- Scripts comunes (bundle ~/bundles/DPI) ----------

        [TestMethod]
        public void Scripts_ShowAlertYEscaparHtmlSinShowMessage()
        {
            string comun = Leer(@"Scripts\DPI\DPI-common.js");
            Assert.IsFalse(comun.Contains("function showMessage"), "se usa showAlert directamente");
            StringAssert.Contains(comun, "function showAlert(type, title, msg, btn1, ");
            // Con 'error' e 'info' la ventana solo tiene el boton Aceptar.
            StringAssert.Matches(Funcion(comun, "showAlert"), new Regex(@"if \(type === 'error' \|\| type === 'info'\) \{\s*this\.buttons\.cancel\.hide\(\);"));
            // escaparHtml (una sola definicion, en DPI-project.js; ambos scripts van en el bundle ~/bundles/DPI).
            Assert.IsFalse(comun.Contains("function escaparHtml("));
            StringAssert.Contains(Leer(@"Scripts\DPI\DPI-project.js"), "function escaparHtml(texto)");
            StringAssert.Contains(Leer(@"App_Start\BundleConfig.cs"), "\"~/Scripts/DPI/DPI*\"");
        }

        // ---------- Maestro de Articulos (Views\Articulo\Index.cshtml) ----------

        [TestMethod]
        public void Articulo_Index_ErroresConShowAlertEscapadoSinAlertDelNavegador()
        {
            string vista = SinComentarios(Leer(@"Views\Articulo\Index.cshtml"));
            Assert.IsFalse(Regex.IsMatch(vista, @"\balert\("), "sin alert() del navegador ni $.alert");
            // Todos los errores pasan por terminarConError, que usa la ventana de alerta: al iniciar (servidor y red) y
            // en el sondeo (servidor -Error/Cancelado- y red).
            StringAssert.Contains(Funcion(vista, "terminarConError"), AlertaDeError);
            Assert.AreEqual(1, Regex.Matches(vista, @"showAlert\('error'").Count);
            Assert.AreEqual(4, Regex.Matches(vista, @"(?<!function )terminarConError\(").Count);
            // Mensaje del servidor (message, o ErrorMessage/ActionMessage de los filtros) con texto por defecto.
            Assert.AreEqual(2, Regex.Matches(vista, @"terminarConError\(mensajeDeRespuesta\(response, '").Count);
            StringAssert.Contains(vista, "showAlert('info', 'Importación', ");
        }

        [TestMethod]
        public void Articulo_Index_SondeoRapidoBarraAl100YTiempoMinimo()
        {
            string vista = SinComentarios(Leer(@"Views\Articulo\Index.cshtml"));
            int intervalo = Constante(vista, "INTERVALO_SONDEO_MS");
            Assert.IsTrue(intervalo > 0 && intervalo <= 500, "intervalo de sondeo " + intervalo);
            StringAssert.Contains(vista, "setTimeout(function () { checkImportStatus(importId); }, INTERVALO_SONDEO_MS);");
            Assert.IsFalse(Regex.IsMatch(vista, @"checkImportStatus\(importId\); \}, \d+\)"), "sin intervalos fijos");
            // Primer sondeo inmediato al recibir el id.
            StringAssert.Matches(Funcion(vista, "importarArticulos"), new Regex(@"if \(response\.success\) \{\s*checkImportStatus\(response\.importId\);"));

            // Texto de estado del servidor como texto.
            StringAssert.Contains(vista, "$('#statusMessage').text(estado");
            Assert.IsFalse(Regex.IsMatch(vista, @"#statusMessage'\)\.html\("));
            // Transicion suave de la barra.
            StringAssert.Matches(vista, new Regex(@"id=""progressBar""[^>]*transition: width"));

            // Al completar: 100 % ANTES de ocultar el panel, y el panel se oculta tras el tiempo minimo.
            int minimo = Constante(vista, "TIEMPO_MINIMO_VISIBLE_MS");
            Assert.IsTrue(minimo >= 500, "tiempo minimo " + minimo);
            string fin = Funcion(vista, "terminarConExito");
            int cien = fin.IndexOf("updateProgressBar(100", StringComparison.Ordinal);
            int ocultar = fin.IndexOf("$('#optimizationStatus').hide();", StringComparison.Ordinal);
            Assert.IsTrue(cien >= 0 && ocultar > cien, "la barra llega al 100 % antes de ocultar el panel");
            StringAssert.Matches(fin, new Regex(@"setTimeout\(function \(\) \{[\s\S]*\$\('#optimizationStatus'\)\.hide\(\);[\s\S]*\}, esperaPanel\(\)\);"));
            // Espera: el tiempo minimo con la barra al 100 % y, ademas, el panel visible al menos ese tiempo desde que se mostro.
            Assert.IsTrue(Constante(vista, "TIEMPO_AL_100_MS") >= 500);
            string espera = Funcion(vista, "esperaPanel");
            StringAssert.Contains(espera, "TIEMPO_AL_100_MS");
            StringAssert.Contains(espera, "TIEMPO_MINIMO_VISIBLE_MS");
            StringAssert.Contains(espera, "inicioPanel");
            StringAssert.Contains(vista, "inicioPanel = Date.now();");
            // Error/Cancelado: se oculta el panel y se avisa sin retardo.
            string error = Funcion(vista, "terminarConError");
            StringAssert.Matches(error, new Regex(@"^\{\s*\$\('#optimizationStatus'\)\.hide\(\);\s*\$\('#fileSelectionPanel'\)\.show\(\);\s*" + Regex.Escape(AlertaDeError) + @"\s*\}$"));
        }

        // ---------- RowData (Views\RowData\Datos.cshtml) ----------

        [TestMethod]
        public void RowData_Datos_ErroresConShowAlertEscapadoSinAlertDelNavegador()
        {
            string vista = SinComentarios(Leer(@"Views\RowData\Datos.cshtml"));
            Assert.IsFalse(Regex.IsMatch(vista, @"\balert\("), "sin alert() del navegador ni $.alert");
            // Error al iniciar, estado Cancelado, estado Error y error de red del sondeo.
            StringAssert.Contains(Funcion(vista, "mostrarErrorInicio"), AlertaDeError);
            string error = Funcion(vista, "terminarConError");
            StringAssert.Contains(error, AlertaDeError);
            Assert.AreEqual(2, Regex.Matches(vista, @"showAlert\('error'").Count);
            StringAssert.Contains(error, "$('#fileSelectionPanel').show();");
            Assert.AreEqual(3, Regex.Matches(vista, @"(?<!function )terminarConError\(").Count, "Cancelado, Error y error de red");
            StringAssert.Contains(vista, "showAlert('info', 'Importación', ");
            // El texto se mantiene tambien en el panel de estado.
            StringAssert.Matches(error, new Regex(@"\$\('#statusMessage'\)\.text\(mensaje\);\s*\$\('#progressBar'\)"));
        }

        [TestMethod]
        public void RowData_Datos_SondeoRapidoBarraAl100YTiempoMinimo()
        {
            string vista = SinComentarios(Leer(@"Views\RowData\Datos.cshtml"));
            int intervalo = Constante(vista, "INTERVALO_SONDEO_MS");
            Assert.IsTrue(intervalo > 0 && intervalo <= 500, "intervalo de sondeo " + intervalo);
            StringAssert.Contains(vista, "setTimeout(function () { checkStatus(importId); }, INTERVALO_SONDEO_MS);");
            Assert.IsFalse(Regex.IsMatch(vista, @"checkStatus\(importId\); \}, \d+\)"), "sin intervalos fijos");
            StringAssert.Matches(vista, new Regex(@"id=""progressBar""[^>]*transition: width"));
            // La barra refleja el progreso del servidor (validando 0-40, importando 40-100) y su texto de estado.
            StringAssert.Contains(vista, "mostrarProgreso(data.Progress, data.Status);");

            int minimo = Constante(vista, "TIEMPO_MINIMO_VISIBLE_MS");
            Assert.IsTrue(minimo >= 500, "tiempo minimo " + minimo);
            string fin = Funcion(vista, "terminarConExito");
            int cien = fin.IndexOf("mostrarProgreso(100", StringComparison.Ordinal);
            int ocultar = fin.IndexOf("$('#optimizationStatus').hide();", StringComparison.Ordinal);
            Assert.IsTrue(cien >= 0 && ocultar > cien, "la barra llega al 100 % antes de ocultar el panel");
            StringAssert.Matches(fin, new Regex(@"\}, esperaPanel\(\)\);"));
            Assert.IsTrue(Constante(vista, "TIEMPO_AL_100_MS") >= 500);
            string espera = Funcion(vista, "esperaPanel");
            StringAssert.Contains(espera, "TIEMPO_AL_100_MS");
            StringAssert.Contains(espera, "inicioPanel");
            StringAssert.Contains(vista, "inicioPanel = Date.now();");
        }

        // ---------- Servidor: fases y progreso del maestro ----------

        [TestMethod]
        public void Validar_InformaDelProgresoPorBloquesDeFilas()
        {
            var hoja = new DataTable("Hoja1");
            foreach (string c in new[] { "CodProd", "Descripcion", "Peso" }) hoja.Columns.Add(c, typeof(object));
            for (int i = 0; i < 12000; i++) hoja.Rows.Add("V" + i, "d", 1);
            var otra = hoja.Clone();
            otra.TableName = "Hoja2";
            otra.Rows.Add("W1", "d", 1);
            var libro = new DataSet();
            libro.Tables.Add(hoja);
            libro.Tables.Add(otra);

            var avances = new List<string>();
            ValidacionMaestro v = MaestroExcel.Validar(libro, (revisadas, total) => avances.Add(revisadas + "/" + total));
            Assert.IsTrue(v.Correcta, v.MensajeError);
            Assert.AreEqual(12001, v.Articulos.Count);
            CollectionAssert.AreEqual(new[] { "5000/12001", "10000/12001", "12001/12001" }, avances);
            // Sin callback, igual que antes.
            Assert.AreEqual(12001, MaestroExcel.Validar(libro).Articulos.Count);
        }

        // Maestro de 12.000 articulos por el camino de la aplicacion (libro .xlsx en segundo plano): se observan las
        // fases de lectura y validacion y el progreso por lote es estrictamente creciente, entre 20 y 99, hasta
        // "Completado" (100). Ganchos internos de prueba, sin depender del tiempo.
        [TestMethod, TestCategory("BD")]
        public void Maestro_ProgresoPorFasesYPorLote()
        {
            var filas = new List<object[]> { AyudaImport.F("CodProd", "Descripcion", "Peso") };
            for (int i = 1; i <= 12000; i++) filas.Add(AyudaImport.F("G" + i.ToString("D5"), "art " + i, 1));
            byte[] xlsx = AyudaImport.Xlsx(filas.ToArray());

            int p = AyudaImport.CrearProyecto();
            var s = IS_Articulo.Para(p);
            var estados = new List<Tuple<string, int>>();
            var trasLote = new List<int>();
            try
            {
                s.AlActualizarEstado = (estado, progreso) => { lock (estados) estados.Add(Tuple.Create(estado, progreso)); };
                s.TrasLote = (lote, token) => trasLote.Add(s.GetCurrentStatus().Progress);
                string id = s.StartImport(xlsx);
                Assert.IsNotNull(id);
                var reloj = Stopwatch.StartNew();
                while (s.EnCurso)
                {
                    if (reloj.Elapsed > TimeSpan.FromSeconds(120)) Assert.Fail("la importacion no termina");
                    Thread.Sleep(50);
                }
                ImportStatus fin = s.GetImportStatus(id);
                Assert.AreEqual("Completado", fin.Status);
                Assert.AreEqual(100, fin.Progress);
                Assert.AreEqual(12000, fin.TotalLineas);

                // Progreso tras cada lote (5.000, 10.000 y 12.000 filas).
                Assert.AreEqual(3, trasLote.Count, string.Join(",", trasLote));
                Assert.IsTrue(trasLote[0] >= 20, "empieza en la fase de insercion: " + trasLote[0]);
                for (int i = 1; i < trasLote.Count; i++)
                    Assert.IsTrue(trasLote[i] > trasLote[i - 1], "estrictamente creciente: " + string.Join(",", trasLote));
                Assert.IsTrue(trasLote.Last() < 100, "por debajo de 100 antes de Completado");

                // Fases en orden y progreso nunca decreciente.
                List<string> textos = estados.Select(e => e.Item1).ToList();
                int leyendo = textos.IndexOf("En progreso (leyendo el archivo)");
                int validando = textos.IndexOf("En progreso (validando el archivo)");
                int importando = textos.FindIndex(t => t.StartsWith("En progreso (importando)", StringComparison.Ordinal));
                int completado = textos.IndexOf("Completado");
                Assert.IsTrue(leyendo >= 0 && validando > leyendo && importando > validando && completado > importando,
                    string.Join(" | ", estados));
                Assert.AreEqual(0, estados[leyendo].Item2);
                Assert.AreEqual(10, estados[validando].Item2);
                Assert.AreEqual(20, estados[importando].Item2);
                Assert.IsTrue(estados.Where(e => e.Item1 == "En progreso (validando el archivo)").All(e => e.Item2 >= 10 && e.Item2 < 20));
                for (int i = 1; i < estados.Count; i++)
                    Assert.IsTrue(estados[i].Item2 >= estados[i - 1].Item2, "progreso decreciente: " + string.Join(" | ", estados));
                Assert.IsTrue(estados.All(e => !e.Item1.StartsWith("Error", StringComparison.Ordinal)));
            }
            finally
            {
                s.AlActualizarEstado = null;
                s.TrasLote = null;
                AyudaImport.EliminarProyecto(p);
            }
        }
    }
}
