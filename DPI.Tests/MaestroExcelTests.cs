using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ClosedXML.Excel;
using DPI.Models.Clases;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Lector/validador del maestro Excel (sin BD): columnas por NOMBRE en cada hoja, filas vacias ignoradas,
    // validacion por fila con la hoja y el numero de fila de Excel (la cabecera es la 1), redondeo del peso,
    // avisos, duplicados (tambien entre hojas) y mensajes.
    [TestClass]
    public class MaestroExcelTests
    {
        private static readonly string[] Cab = { "CodProd", "Descripcion", "Peso" };
        private const string PrefijoErrores = "El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. ";

        // Hoja hecha a mano (columnas de tipo object, como las de ExcelDataReader). Fila null = fila vacia.
        private static DataTable Hoja(string nombre, string[] cabecera, params object[][] filas)
        {
            var t = new DataTable(nombre);
            foreach (string c in cabecera) t.Columns.Add(c, typeof(object));
            foreach (object[] f in filas) t.Rows.Add(f ?? new object[cabecera.Length]);
            return t;
        }

        private static DataSet Libro(params DataTable[] hojas)
        {
            var ds = new DataSet();
            foreach (DataTable h in hojas) ds.Tables.Add(h);
            return ds;
        }

        private static object[] F(params object[] v) { return v; }

        private static ValidacionMaestro Validar(params DataTable[] hojas)
        {
            return MaestroExcel.Validar(Libro(hojas));
        }

        // Articulos como "Hoja|fila|codigo|descripcion|peso".
        private static List<string> Articulos(ValidacionMaestro v)
        {
            return v.Articulos.Select(a => a.Hoja + "|" + a.Fila + "|" + a.Codigo + "|" + a.Descripcion + "|" + a.Peso).ToList();
        }

        private static List<string> Correcto(ValidacionMaestro v)
        {
            Assert.IsTrue(v.Correcta, "errores: " + v.MensajeError);
            Assert.IsNull(v.MensajeError);
            Assert.AreEqual(0, v.TotalErrores);
            return Articulos(v);
        }

        // Una sola hoja "Datos" con la cabecera estandar y una fila (la 2) con error: devuelve el mensaje.
        private static string UnError(params object[] fila)
        {
            var v = Validar(Hoja("Datos", Cab, fila));
            Assert.IsFalse(v.Correcta);
            Assert.AreEqual(1, v.TotalErrores, v.MensajeError);
            Assert.AreEqual(0, v.Articulos.Count, "con errores no se devuelven articulos");
            return v.Errores.Single();
        }

        // ---------- Cabeceras ----------

        [TestMethod]
        public void Cabeceras_OtroOrdenMayusculasEspaciosYTilde_SeLeenPorNombre()
        {
            CollectionAssert.AreEqual(new[] { "H|2|A1|uno|5" },
                Correcto(Validar(Hoja("H", new[] { "  Descripción ", "PESO", "codprod " }, F("uno", 5, "A1")))));
            CollectionAssert.AreEqual(new[] { "H|2|A1|uno|5" },
                Correcto(Validar(Hoja("H", new[] { "descripcion", "Peso", "CODPROD" }, F("uno", 5, "A1")))));
        }

        [TestMethod]
        public void Cabeceras_ColumnasExtra_SeIgnoran()
        {
            CollectionAssert.AreEqual(new[] { "H|2|A1|uno|5", "H|3|A2|dos|6" },
                Correcto(Validar(Hoja("H", new[] { "Familia", "Peso", "Otra", "Descripcion", "X", "CodProd", "Y" },
                    F("f", 5, "o", "uno", "x", "A1", "y"), F("f", 6, "o", "dos", "x", "A2", "y")))));
        }

        [TestMethod]
        public void Cabeceras_HojaConDatosSinUnaColumna_ErrorConElNombreDeLaHoja()
        {
            var v = Validar(Hoja("Hoja1", Cab, F("A1", "a", 1)), Hoja("Datos", new[] { "CodProd", "Descripcion" }, F("B1", "b")));
            Assert.IsFalse(v.Correcta);
            Assert.AreEqual("La hoja «Datos» no tiene las columnas obligatorias CodProd, Descripcion y Peso.", v.MensajeError);
            Assert.AreEqual(0, v.Articulos.Count);
            // Columna mal escrita o titulo encima de la cabecera: tampoco estan las tres.
            Assert.AreEqual("La hoja «H» no tiene las columnas obligatorias CodProd, Descripcion y Peso.",
                Validar(Hoja("H", new[] { "CodProd", "Descrip", "Peso" }, F("A1", "a", 1))).MensajeError);
            Assert.AreEqual("La hoja «H» no tiene las columnas obligatorias CodProd, Descripcion y Peso.",
                Validar(Hoja("H", new[] { "Maestro de articulos" }, F("CodProd"), F("A1"))).MensajeError);
        }

        [TestMethod]
        public void Hojas_DosHojasConDistintoOrden_SeImportanBienSinIntercambiar()
        {
            CollectionAssert.AreEqual(new[] { "Hoja1|2|A1|a|1", "Hoja2|2|B1|desc B1|7", "Hoja3|2|C1|desc C1|8" },
                Correcto(Validar(Hoja("Hoja1", Cab, F("A1", "a", 1)),
                                 Hoja("Hoja2", new[] { "Descripcion", "CodProd", "Peso" }, F("desc B1", "B1", 7)),
                                 Hoja("Hoja3", new[] { "Peso", "CodProd", "Descripcion" }, F(8, "C1", "desc C1")))));
        }

        [TestMethod]
        public void Hojas_VaciaOSinColumnasOSoloConFilasVacias_SeIgnoran()
        {
            CollectionAssert.AreEqual(new[] { "Hoja1|2|A1|a|1" },
                Correcto(Validar(Hoja("Hoja1", Cab, F("A1", "a", 1)),
                                 Hoja("SoloCabecera", Cab),
                                 Hoja("SinColumnas", new string[0]),
                                 Hoja("Notas", new[] { "Notas" }),
                                 Hoja("NotasVacias", new[] { "Notas" }, F((object)null), F("  ")))));
        }

        // ---------- Filas vacias y libro sin articulos ----------

        [TestMethod]
        public void Filas_VaciasEnCualquierPosicion_SeIgnoranYLaFilaSigueSiendoLaDeExcel()
        {
            CollectionAssert.AreEqual(new[] { "H|3|A1|a|1", "H|6|A2|b|2" },
                Correcto(Validar(Hoja("H", new[] { "CodProd", "Descripcion", "Peso", "Otra" },
                    F(null, " ", "", "x"), F("A1", "a", 1, null), null, F(DBNull.Value, null, "  ", null), F("A2", "b", 2, null), null))));
        }

        [TestMethod]
        public void SinArticulos_SoloCabeceraOSoloFilasVacias_Error()
        {
            Assert.AreEqual("El archivo no contiene artículos.", Validar(Hoja("H", Cab)).MensajeError);
            Assert.AreEqual("El archivo no contiene artículos.", Validar(Hoja("H", Cab, null, F(" ", "", null))).MensajeError);
            Assert.AreEqual("El archivo no contiene artículos.", Validar(Hoja("H", Cab), Hoja("Otra", new string[0])).MensajeError);
            Assert.AreEqual("El archivo no contiene artículos.", Validar().MensajeError);
            Assert.IsFalse(Validar(Hoja("H", Cab)).Correcta);
        }

        // ---------- Validacion por fila ----------

        [TestMethod]
        public void Codigo_VacioOMasDe50_ErrorConHojaYFila()
        {
            Assert.AreEqual("Hoja «Datos», fila 2: el código está vacío.", UnError(null, "a", 1));
            Assert.AreEqual("Hoja «Datos», fila 2: el código está vacío.", UnError("   ", "a", 1));
            Assert.AreEqual("Hoja «Datos», fila 2: el código supera los 50 caracteres.", UnError(new string('X', 51), "a", 1));
            // 50 caracteres (tras recortar los espacios) es valido.
            CollectionAssert.AreEqual(new[] { "H|2|" + new string('X', 50) + "|a|1" },
                Correcto(Validar(Hoja("H", Cab, F(" " + new string('X', 50) + " ", "a", 1)))));
        }

        [TestMethod]
        public void Descripcion_VaciaOMasDe100_ErrorConHojaYFila()
        {
            Assert.AreEqual("Hoja «Datos», fila 2: la descripción está vacía.", UnError("A1", null, 1));
            Assert.AreEqual("Hoja «Datos», fila 2: la descripción está vacía.", UnError("A1", "  ", 1));
            Assert.AreEqual("Hoja «Datos», fila 2: la descripción supera los 100 caracteres.", UnError("A1", new string('d', 101), 1));
            CollectionAssert.AreEqual(new[] { "H|2|A1|" + new string('d', 100) + "|1" },
                Correcto(Validar(Hoja("H", Cab, F("A1", new string('d', 100), 1)))));
        }

        [TestMethod]
        public void Peso_NoNumericoNegativoEnormeOVacio_ErrorConHojaYFila()
        {
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «abc» no es un número.", UnError("A1", "a", "abc"));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «2,5» no es un número.", UnError("A1", "a", "2,5"));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «1e3» no es un número.", UnError("A1", "a", "1e3"));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «True» no es un número.", UnError("A1", "a", true));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso no puede ser negativo.", UnError("A1", "a", -3));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso no puede ser negativo.", UnError("A1", "a", -0.3));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso no puede ser negativo.", UnError("A1", "a", "-1"));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «3000000000» es demasiado grande.", UnError("A1", "a", 3000000000d));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso «2147483647.5» es demasiado grande.", UnError("A1", "a", "2147483647.5"));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso está vacío.", UnError("A1", "a", null));
            Assert.AreEqual("Hoja «Datos», fila 2: el peso está vacío.", UnError("A1", "a", " "));
            // Un valor muy largo se acorta en el mensaje.
            StringAssert.EndsWith(UnError("A1", "a", new string('z', 200)), "…» no es un número.");
        }

        [TestMethod]
        public void Peso_TextoNumericoConPuntoOEntero_SeAcepta()
        {
            CollectionAssert.AreEqual(new[] { "H|2|A1|a|5", "H|3|A2|b|3", "H|4|A3|c|7", "H|5|A4|d|2147483647" },
                Correcto(Validar(Hoja("H", Cab, F("A1", "a", "5"), F("A2", "b", " 2.5 "), F("A3", "c", 7m), F("A4", "d", 2147483647d)))));
        }

        [TestMethod]
        public void Peso_Decimal_SeRedondeaAlMasProximoAlejandoseDelCero_YAvisa()
        {
            var v = Validar(Hoja("H", Cab, F("A1", "a", 0.33), F("A2", "b", 0.5), F("A3", "c", 2.5), F("A4", "d", 3.5),
                                            F("A5", "e", 524.6), F("A6", "f", 2), F("A7", "g", 0), F("A8", "h", 1.5)));
            CollectionAssert.AreEqual(new[] { "H|2|A1|a|0", "H|3|A2|b|1", "H|4|A3|c|3", "H|5|A4|d|4", "H|6|A5|e|525", "H|7|A6|f|2", "H|8|A7|g|0", "H|9|A8|h|2" },
                Correcto(v));
            CollectionAssert.AreEqual(new[]
            {
                "6 artículos tenían un peso con decimales y se han redondeado al entero más próximo.",
                "2 artículos han quedado con peso 0."
            }, v.Avisos.ToList());
        }

        [TestMethod]
        public void Avisos_SoloSiHayDecimalesOCeros_EnSingularConUno()
        {
            Assert.AreEqual(0, Validar(Hoja("H", Cab, F("A1", "a", 1), F("A2", "b", 2.0))).Avisos.Count);
            CollectionAssert.AreEqual(new[] { "1 artículo ha quedado con peso 0." }, Validar(Hoja("H", Cab, F("A1", "a", 0))).Avisos.ToList());
            CollectionAssert.AreEqual(new[] { "1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo." },
                Validar(Hoja("H", Cab, F("A1", "a", 1.2))).Avisos.ToList());
            CollectionAssert.AreEqual(new[]
            {
                "1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo.",
                "2 artículos han quedado con peso 0."
            }, Validar(Hoja("H", Cab, F("A1", "a", 0.2), F("A2", "b", 0))).Avisos.ToList());
            CollectionAssert.AreEqual(new[]
            {
                "2 artículos tenían un peso con decimales y se han redondeado al entero más próximo.",
                "1 artículo ha quedado con peso 0."
            }, Validar(Hoja("H", Cab, F("A1", "a", 0.2), F("A2", "b", 1.7))).Avisos.ToList());
        }

        // ---------- Columnas repetidas ----------

        [TestMethod]
        public void Cabeceras_ColumnaRepetida_ErrorConLaHojaYLaColumna()
        {
            Assert.AreEqual("La hoja «H» tiene la columna Peso repetida.",
                Validar(Hoja("H", new[] { "CodProd", "Descripcion", "Peso", " PESO " }, F("A1", "a", 1, 2))).MensajeError);
            Assert.AreEqual("La hoja «H» tiene la columna Descripcion repetida.",
                Validar(Hoja("H", new[] { "CodProd", "Descripcion", "Peso", "Descripción" }, F("A1", "a", 1, "b"))).MensajeError);
            Assert.AreEqual("La hoja «Dos» tiene la columna CodProd repetida.",
                Validar(Hoja("Uno", Cab, F("A1", "a", 1)), Hoja("Dos", new[] { "codprod", "Descripcion", "Peso", "CodProd" }, F("B1", "b", 1, "B2"))).MensajeError);
            // Repetida aunque falte otra columna: se informa de la repetida.
            Assert.AreEqual("La hoja «H» tiene la columna CodProd repetida.",
                Validar(Hoja("H", new[] { "CodProd", "CodProd ", "Peso" }, F("A1", "A2", 1))).MensajeError);
            // Una hoja sin datos se ignora aunque tenga columnas repetidas.
            Assert.IsTrue(Validar(Hoja("H", Cab, F("A1", "a", 1)), Hoja("Vacia", new[] { "Peso", "peso" })).Correcta);
        }

        [TestMethod]
        public void Xlsx_ColumnaRepetida_ErrorConLaHojaYLaColumna()
        {
            byte[] xlsx = AyudaImport.Xlsx(Tuple.Create("Datos", new[] { new object[] { "CodProd", "Descripcion", "Peso", "codprod" }, new object[] { "A1", "a", 1, "A2" } }));
            Assert.AreEqual("La hoja «Datos» tiene la columna CodProd repetida.", ValidarXlsx(xlsx).MensajeError);
        }

        // ---------- Celdas de error, booleanas, fechas y horas (comportamiento real de ExcelDataReader 3.6) ----------

        // ExcelDataReader 3.6 lee las celdas con error (#N/A, #DIV/0!, o una formula sin valor calculado) como vacias:
        // en el codigo o el peso dan "está vacío"; booleanos, fechas y horas llegan como bool/DateTime/TimeSpan: en el
        // peso "no es un número"; en el codigo se guarda su texto (como hasta ahora).
        [TestMethod]
        public void Xlsx_CeldasDeErrorBooleanasYFechas()
        {
            var cultura = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("es-ES");
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.Worksheets.Add("H");
                    ws.Cell(1, 1).Value = "CodProd"; ws.Cell(1, 2).Value = "Descripcion"; ws.Cell(1, 3).Value = "Peso";
                    ws.Cell(2, 1).Value = XLError.NoValueAvailable; ws.Cell(2, 2).Value = "a"; ws.Cell(2, 3).Value = 1;
                    ws.Cell(3, 1).Value = "B"; ws.Cell(3, 2).Value = "b"; ws.Cell(3, 3).Value = XLError.DivisionByZero;
                    ws.Cell(4, 1).Value = "C"; ws.Cell(4, 2).Value = "c"; ws.Cell(4, 3).FormulaA1 = "NA()";
                    ws.Cell(5, 1).Value = "D"; ws.Cell(5, 2).Value = "d"; ws.Cell(5, 3).Value = false;
                    ws.Cell(6, 1).Value = "E"; ws.Cell(6, 2).Value = "e"; ws.Cell(6, 3).Value = new DateTime(2020, 2, 1, 13, 5, 0);
                    ws.Cell(7, 1).Value = "F"; ws.Cell(7, 2).Value = "f"; ws.Cell(7, 3).Value = TimeSpan.FromHours(30);
                    ws.Cell(8, 1).Value = XLError.NoValueAvailable; ws.Cell(8, 2).Value = XLError.NoValueAvailable; ws.Cell(8, 3).Value = XLError.NoValueAvailable;
                    using (var ms = new MemoryStream())
                    {
                        wb.SaveAs(ms);
                        Assert.AreEqual(PrefijoErrores + "Hoja «H», fila 2: el código está vacío; Hoja «H», fila 3: el peso está vacío; " +
                                        "Hoja «H», fila 4: el peso está vacío; Hoja «H», fila 5: el peso «False» no es un número; " +
                                        "Hoja «H», fila 6: el peso «01/02/2020 13:05:00» no es un número; Hoja «H», fila 7: el peso «1.06:00:00» no es un número.",
                            ValidarXlsx(ms.ToArray()).MensajeError, "la fila 8 (todo errores) se ignora como vacia");
                    }
                }
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.Worksheets.Add("H");
                    ws.Cell(1, 1).Value = "CodProd"; ws.Cell(1, 2).Value = "Descripcion"; ws.Cell(1, 3).Value = "Peso";
                    ws.Cell(2, 1).Value = true; ws.Cell(2, 2).Value = "a"; ws.Cell(2, 3).Value = 1;
                    ws.Cell(3, 1).Value = new DateTime(2020, 2, 1); ws.Cell(3, 2).Value = "b"; ws.Cell(3, 3).Value = 2;
                    using (var ms = new MemoryStream())
                    {
                        wb.SaveAs(ms);
                        CollectionAssert.AreEqual(new[] { "H|2|True|a|1", "H|3|01/02/2020 0:00:00|b|2" }, Correcto(ValidarXlsx(ms.ToArray())));
                    }
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = cultura; }
        }

        // ---------- Formato .xls (Excel 97-2003) ----------

        private static byte[] RecursoXls()
        {
            using (Stream s = typeof(MaestroExcelTests).Assembly.GetManifestResourceStream("DPI.Tests.Datos.maestro.xls"))
            using (var ms = new MemoryStream())
            {
                Assert.IsNotNull(s, "falta el recurso Datos\\maestro.xls");
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        [TestMethod]
        public void Xls_Excel97_SeLeeIgualQueXlsx()
        {
            var v = ValidarXlsx(RecursoXls());
            CollectionAssert.AreEqual(new[] { "Datos|2|A1|uno|1", "Datos|3|2|dos|3", "Datos|5|B3|Descripción con tilde y Ñ|0", "Otra|2|C7|siete|7" }, Correcto(v));
            CollectionAssert.AreEqual(new[]
            {
                "1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo.",
                "1 artículo ha quedado con peso 0."
            }, v.Avisos.ToList());
        }

        [TestMethod]
        public void Errores_VariasFilasYHojas_EnOrdenConHojaYFila()
        {
            var v = Validar(Hoja("Uno", Cab, F("A1", "a", 1), F("", "b", 1)),
                            Hoja("Dos", new[] { "Peso", "Descripcion", "CodProd" }, F("x", "c", "C1"), null, F(1, "", "D1")));
            Assert.IsFalse(v.Correcta);
            Assert.AreEqual(3, v.TotalErrores);
            Assert.AreEqual(PrefijoErrores + "Hoja «Uno», fila 3: el código está vacío; Hoja «Dos», fila 2: el peso «x» no es un número; " +
                            "Hoja «Dos», fila 4: la descripción está vacía.", v.MensajeError);
            Assert.AreEqual(0, v.Articulos.Count);
        }

        [TestMethod]
        public void Errores_MasDe10_SeMuestran10YCuantosMas()
        {
            var filas = Enumerable.Range(0, 13).Select(i => F(null, "d", 1)).ToArray();
            var v = Validar(Hoja("Datos", Cab, filas));
            Assert.AreEqual(13, v.TotalErrores);
            Assert.AreEqual(10, v.Errores.Count);
            string esperado = PrefijoErrores + string.Join("; ", Enumerable.Range(2, 10).Select(n => "Hoja «Datos», fila " + n + ": el código está vacío")) + " (y 3 más).";
            Assert.AreEqual(esperado, v.MensajeError);
        }

        [TestMethod]
        public void Errores_UnaFilaConVariosProblemas_CuentaUnSoloError()
        {
            var v = Validar(Hoja("Datos", Cab, F(null, null, "abc")));
            Assert.AreEqual(1, v.TotalErrores);
            Assert.AreEqual("Hoja «Datos», fila 2: el código está vacío.", v.Errores.Single());
        }

        // ---------- Codigos ----------

        [TestMethod]
        public void Codigo_SeRecortaYLosNumerosEnterosSinDecimales()
        {
            var cultura = Thread.CurrentThread.CurrentCulture;
            try
            {
                // Los demas numeros como hoy: con la cultura del servidor (es-ES).
                Thread.CurrentThread.CurrentCulture = new CultureInfo("es-ES");
                CollectionAssert.AreEqual(new[] { "H|2|2|a|1", "H|3|0002|b|1", "H|4|12345678901|c|1", "H|5|2,5|d|1", "H|6|1E+20|e|1", "H|7|A1|f|1", "H|8|7|g|1", "H|9|-4|h|1" },
                    Correcto(Validar(Hoja("H", Cab, F(2d, "a", 1), F("0002", "b", 1), F(12345678901d, "c", 1), F(2.5, "d", 1), F(1e20, "e", 1),
                                                    F("  A1 ", "f", 1), F(7, "g", 1), F(-4d, "h", 1)))));
            }
            finally { Thread.CurrentThread.CurrentCulture = cultura; }
        }

        [TestMethod]
        public void Duplicados_SinMayusculasNiEspacios_TambienEntreHojas()
        {
            var v = Validar(Hoja("Uno", Cab, F("A1", "a", 1), F("a1", "b", 1), F("B1", "c", 1)),
                            Hoja("Dos", Cab, F("A1 ", "d", 1), F(" b1", "e", 1), F("C1", "f", 1)));
            Assert.IsFalse(v.Correcta);
            Assert.AreEqual("El maestro contiene códigos de artículo duplicados: A1, B1. No se ha importado nada; el maestro anterior se mantiene.", v.MensajeError);
            Assert.AreEqual(0, v.Articulos.Count);
            // Distinguen acentos (como la BD).
            Assert.AreEqual(4, Correcto(Validar(Hoja("H", Cab, F("PEÑA", "a", 1), F("PENA", "b", 1), F("CAFÉ", "c", 1), F("CAFE", "d", 1)))).Count);
        }

        [TestMethod]
        public void Duplicados_MasDe10_SeMuestran10YCuantosMas()
        {
            var filas = Enumerable.Range(1, 12).SelectMany(i => new[] { F("D" + i, "a", 1), F("d" + i, "b", 1) }).ToArray();
            Assert.AreEqual("El maestro contiene códigos de artículo duplicados: " + string.Join(", ", Enumerable.Range(1, 10).Select(i => "D" + i)) +
                            " (y 2 más). No se ha importado nada; el maestro anterior se mantiene.", Validar(Hoja("H", Cab, filas)).MensajeError);
        }

        [TestMethod]
        public void Prioridad_ColumnasAntesQueFilasYFilasAntesQueDuplicados()
        {
            Assert.AreEqual("La hoja «B» no tiene las columnas obligatorias CodProd, Descripcion y Peso.",
                Validar(Hoja("A", Cab, F(null, "a", 1)), Hoja("B", new[] { "CodProd" }, F("X"))).MensajeError);
            Assert.AreEqual(PrefijoErrores + "Hoja «A», fila 4: el peso «x» no es un número.",
                Validar(Hoja("A", Cab, F("A1", "a", 1), F("A1", "b", 1), F("A2", "c", "x"))).MensajeError);
        }

        // ---------- Con un libro real (ClosedXML -> ExcelDataReader) ----------

        private static ValidacionMaestro ValidarXlsx(byte[] xlsx)
        {
            return MaestroExcel.Validar(MaestroExcel.LeerExcel(xlsx));
        }

        [TestMethod]
        public void Xlsx_FilaDeExcelCorrectaConFilasVaciasIntermediasYFinalesConFormato()
        {
            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Datos");
                object[][] filas =
                {
                    new object[] { "CodProd", "Descripcion", "Peso" },
                    new object[] { "A1", "a", 1 },
                    null, null,
                    new object[] { "A2", "b", "abc" },
                    null,
                    new object[] { null, "c", 2 },
                };
                for (int f = 0; f < filas.Length; f++)
                    if (filas[f] != null)
                        for (int c = 0; c < 3; c++) AyudaImport.Poner(ws.Cell(f + 1, c + 1), filas[f][c]);
                ws.Range(9, 1, 12, 3).Style.Fill.BackgroundColor = XLColor.Yellow; // vacias con formato al final
                ws.Cell(10, 2).Value = "";                                         // y una celda de texto vacio
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    var v = ValidarXlsx(ms.ToArray());
                    Assert.AreEqual(PrefijoErrores + "Hoja «Datos», fila 5: el peso «abc» no es un número; Hoja «Datos», fila 7: el código está vacío.", v.MensajeError);
                }
            }
        }

        [TestMethod]
        public void Xlsx_CabecerasConTildeYEspacios_DosHojasEnDistintoOrden_YHojaVacia()
        {
            byte[] xlsx = AyudaImport.Xlsx(
                Tuple.Create("Uno", new[] { new object[] { " Descripción", "CodProd", "Peso " }, new object[] { "desc A1", "A1", 1.5 } }),
                Tuple.Create("Dos", new[] { new object[] { "Peso", "Otra", "codprod", "DESCRIPCION" }, new object[] { 7, "x", 2, "desc 2" } }),
                Tuple.Create("Vacia", new object[0][]),
                Tuple.Create("SoloCabecera", new[] { new object[] { "Notas" } }));
            var v = ValidarXlsx(xlsx);
            CollectionAssert.AreEqual(new[] { "Uno|2|A1|desc A1|2", "Dos|2|2|desc 2|7" }, Correcto(v));
            CollectionAssert.AreEqual(new[] { "1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo." }, v.Avisos.ToList());
        }

        // La cabecera tiene que estar en la fila 1 de la hoja; con la fila 1 vacia la hoja no tiene las columnas.
        [TestMethod]
        public void Xlsx_FilasVaciasAntesDeLaCabecera_HojaSinColumnas()
        {
            byte[] xlsx = AyudaImport.Xlsx(Tuple.Create("Datos", new[] { null, new object[] { "CodProd", "Descripcion", "Peso" }, new object[] { "A1", "a", "x" } }));
            Assert.AreEqual("La hoja «Datos» no tiene las columnas obligatorias CodProd, Descripcion y Peso.", ValidarXlsx(xlsx).MensajeError);
        }

        [TestMethod]
        public void Xlsx_SoloCabecera_SinArticulos()
        {
            Assert.AreEqual("El archivo no contiene artículos.", ValidarXlsx(AyudaImport.Xlsx(new[] { new object[] { "CodProd", "Descripcion", "Peso" } })).MensajeError);
        }

        [TestMethod]
        public void LeerExcel_NoEsUnLibro_ErrorClaro()
        {
            foreach (byte[] datos in new[] { Encoding.UTF8.GetBytes("CodProd;Descripcion;Peso\r\nA1;a;1\r\n"), new byte[0], new byte[] { 0x50, 0x4B, 3, 4, 0, 0 } })
            {
                try
                {
                    MaestroExcel.LeerExcel(datos);
                    Assert.Fail("se esperaba error");
                }
                catch (InvalidDataException e)
                {
                    Assert.AreEqual("El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).", e.Message);
                }
            }
        }
    }
}
