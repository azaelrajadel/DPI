using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ClosedXML.Excel;
using DPI.Models.Clases;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Juego de ficheros de prueba de las importaciones (carpeta DatosPrueba junto a la solución, generada con
    // Generar-DatosPrueba.ps1 con los parámetros por defecto). Se comprueban con los validadores REALES de la
    // aplicación (MaestroExcel.LeerExcel/Validar y RowDataCsv.Validar/Filas), sin BD. Si la carpeta o un fichero no
    // existe (otro equipo), la prueba queda inconclusa. Los mensajes esperados son los que documenta LEEME.md.
    [TestClass]
    public class DatosPruebaTests
    {
        private const string Categoria = "DatosPrueba";
        private const string PrefijoMaestro = "El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. ";
        private const string PrefijoRowData = "El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. ";
        private const string Fecha = " no tiene el formato dd/mm/aaaa";
        private const string Cantidad = " no es un número entero";
        private const string Columnas = ": se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay ";

        // Valores de la generación por defecto (-FilasRowData 1000000 -Articulos 800 -Semilla 20261223).
        private const int ArticulosMaestro01 = 800;
        private const int LineasRowData01 = 1000000;
        private const int PedidosRowData01 = 122591;
        private const int DescartesRowData01 = 9944;
        private static readonly string Codigo50 = "CODIGO-DE-CINCUENTA-CARACTERES-EXACTOS-ZZZZZZZZZZZ";
        private static readonly string[] Especiales =
        {
            "CAÑA01", "PIÑA02", "ÁCIDO03", "0042", "0007", "REF-ESPECIAL-20CHARS", Codigo50, "DESC100", "CAFÉ09", "MUÑECA10"
        };

        private static string _carpeta;

        private static string Carpeta()
        {
            if (_carpeta != null) return _carpeta;
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                string candidata = Path.Combine(dir.FullName, "DatosPrueba");
                if (Directory.Exists(candidata)) return _carpeta = candidata;
                dir = dir.Parent;
            }
            Assert.Inconclusive("No se encuentra la carpeta DatosPrueba subiendo desde " + AppDomain.CurrentDomain.BaseDirectory +
                                ". Genérela con DatosPrueba\\Generar-DatosPrueba.ps1.");
            return null;
        }

        private static string Ruta(string fichero)
        {
            string ruta = Path.Combine(Carpeta(), fichero);
            if (!File.Exists(ruta))
                Assert.Inconclusive("No existe el fichero de prueba " + ruta + ". Regenérelo con Generar-DatosPrueba.ps1.");
            return ruta;
        }

        // ---------- Maestro ----------

        private static ValidacionMaestro ValidarMaestro(string fichero)
        {
            return MaestroExcel.Validar(MaestroExcel.LeerExcel(File.ReadAllBytes(Ruta(fichero))));
        }

        private static ValidacionMaestro MaestroCorrecto(string fichero, int articulos)
        {
            ValidacionMaestro v = ValidarMaestro(fichero);
            Assert.IsTrue(v.Correcta, fichero + ": " + v.MensajeError);
            Assert.AreEqual(articulos, v.Articulos.Count, fichero);
            return v;
        }

        private static HashSet<string> CodigosMaestro01()
        {
            return new HashSet<string>(MaestroCorrecto("Maestro_01_valido.xlsx", ArticulosMaestro01).Articulos.Select(a => a.Codigo), StringComparer.Ordinal);
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro01_Valido_800ArticulosConLosEspeciales()
        {
            ValidacionMaestro v = MaestroCorrecto("Maestro_01_valido.xlsx", ArticulosMaestro01);
            Assert.AreEqual(0, v.Avisos.Count, string.Join(" | ", v.Avisos));
            Assert.IsTrue(v.Articulos.All(a => a.Hoja == "Articulos" && a.Peso >= 1 && a.Peso <= 2500));
            var codigos = v.Articulos.Select(a => a.Codigo).ToList();
            foreach (string e in Especiales) CollectionAssert.Contains(codigos, e, e);
            Assert.AreEqual(50, Codigo50.Length);
            Assert.AreEqual(20, "REF-ESPECIAL-20CHARS".Length);
            Assert.AreEqual(100, v.Articulos.Single(a => a.Codigo == "DESC100").Descripcion.Length);
            Assert.AreEqual(790, codigos.Count(c => c.StartsWith("ART", StringComparison.Ordinal)));
            Assert.AreEqual(2, v.Articulos.First().Fila);
            Assert.AreEqual(801, v.Articulos.Last().Fila);
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro02_PesosDecimalesYCero_ImportaConAvisos()
        {
            ValidacionMaestro v = MaestroCorrecto("Maestro_02_avisos_peso.xlsx", ArticulosMaestro01);
            CollectionAssert.AreEqual(new[]
            {
                "30 artículos tenían un peso con decimales y se han redondeado al entero más próximo.",
                "16 artículos han quedado con peso 0."
            }, v.Avisos.ToArray());
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro03_ColumnasExtraYOtroOrden_MismosArticulosQueElMaestro01()
        {
            var esperado = MaestroCorrecto("Maestro_01_valido.xlsx", ArticulosMaestro01).Articulos.Select(a => a.Codigo + "|" + a.Descripcion + "|" + a.Peso).ToList();
            ValidacionMaestro v = MaestroCorrecto("Maestro_03_columnas_extra_y_orden.xlsx", ArticulosMaestro01);
            CollectionAssert.AreEqual(esperado, v.Articulos.Select(a => a.Codigo + "|" + a.Descripcion + "|" + a.Peso).ToList());
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro04_DosHojasYUnaVacia_MismosArticulosQueElMaestro01()
        {
            var esperado = MaestroCorrecto("Maestro_01_valido.xlsx", ArticulosMaestro01).Articulos.Select(a => a.Codigo + "|" + a.Descripcion + "|" + a.Peso).ToList();
            ValidacionMaestro v = MaestroCorrecto("Maestro_04_varias_hojas.xlsx", ArticulosMaestro01);
            CollectionAssert.AreEqual(esperado, v.Articulos.Select(a => a.Codigo + "|" + a.Descripcion + "|" + a.Peso).ToList());
            CollectionAssert.AreEqual(new[] { "Almacen Norte", "Almacen Sur" }, v.Articulos.Select(a => a.Hoja).Distinct().ToArray());
            Assert.AreEqual(400, v.Articulos.Count(a => a.Hoja == "Almacen Norte"));
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro05_Grande_12000Articulos()
        {
            ValidacionMaestro v = MaestroCorrecto("Maestro_05_grande_12000.xlsx", 12000);
            Assert.AreEqual(11200, v.Articulos.Count(a => a.Codigo.StartsWith("EXT", StringComparison.Ordinal)));
            Assert.AreEqual(12001, v.Articulos.Last().Fila);
        }

        [TestMethod, TestCategory(Categoria)]
        public void Maestro06_CodigosNumericos_SeGuardanSinDecimales()
        {
            ValidacionMaestro v = MaestroCorrecto("Maestro_06_codigos_numericos.xlsx", 200);
            var codigos = v.Articulos.Select(a => a.Codigo).ToList();
            CollectionAssert.Contains(codigos, "1001");
            CollectionAssert.Contains(codigos, "1100");
            CollectionAssert.Contains(codigos, "TXT-001");
            Assert.AreEqual(100, codigos.Count(c => c.All(char.IsDigit)));
        }

        private static readonly Dictionary<string, string> ErroresMaestro = new Dictionary<string, string>
        {
            ["Maestro_ERR_01_duplicados.xlsx"] =
                "El maestro contiene códigos de artículo duplicados: A1, B2, C3. No se ha importado nada; el maestro anterior se mantiene.",
            ["Maestro_ERR_02_sin_columna_Peso.xlsx"] =
                "La hoja «Articulos» no tiene las columnas obligatorias CodProd, Descripcion y Peso.",
            ["Maestro_ERR_03_pesos_invalidos.xlsx"] = PrefijoMaestro +
                "Hoja «Articulos», fila 3: el peso «abc» no es un número; Hoja «Articulos», fila 4: el peso «2,5» no es un número; " +
                "Hoja «Articulos», fila 5: el peso no puede ser negativo; Hoja «Articulos», fila 6: el peso está vacío.",
            ["Maestro_ERR_04_codigo_y_descripcion.xlsx"] = PrefijoMaestro +
                "Hoja «Articulos», fila 3: el código está vacío; Hoja «Articulos», fila 4: el código supera los 50 caracteres; " +
                "Hoja «Articulos», fila 5: la descripción está vacía; Hoja «Articulos», fila 6: la descripción supera los 100 caracteres.",
            ["Maestro_ERR_05_solo_cabecera.xlsx"] = "El archivo no contiene artículos.",
            ["Maestro_ERR_06_columna_repetida.xlsx"] = "La hoja «Articulos» tiene la columna Peso repetida.",
            ["Maestro_ERR_07_mas_de_10_errores.xlsx"] = PrefijoMaestro +
                "Hoja «Articulos», fila 2: el peso no puede ser negativo; Hoja «Articulos», fila 3: el código está vacío; " +
                "Hoja «Articulos», fila 4: el peso «kg» no es un número; Hoja «Articulos», fila 5: el peso no puede ser negativo; " +
                "Hoja «Articulos», fila 6: el código está vacío; Hoja «Articulos», fila 7: el peso «kg» no es un número; " +
                "Hoja «Articulos», fila 8: el peso no puede ser negativo; Hoja «Articulos», fila 9: el código está vacío; " +
                "Hoja «Articulos», fila 10: el peso «kg» no es un número; Hoja «Articulos», fila 11: el peso no puede ser negativo (y 3 más).",
        };

        [TestMethod, TestCategory(Categoria)]
        public void MaestrosErr_FallanConElMensajeEsperadoYSinArticulos()
        {
            foreach (var caso in ErroresMaestro)
            {
                ValidacionMaestro v = ValidarMaestro(caso.Key);
                Assert.IsFalse(v.Correcta, caso.Key);
                Assert.AreEqual(0, v.Articulos.Count, caso.Key);
                Assert.AreEqual(caso.Value, v.MensajeError, caso.Key);
            }
            Assert.AreEqual(13, ValidarMaestro("Maestro_ERR_07_mas_de_10_errores.xlsx").TotalErrores);
        }

        [TestMethod, TestCategory(Categoria)]
        public void MaestroErr08_NoEsExcel_ErrorDeLibroNoValido()
        {
            byte[] datos = File.ReadAllBytes(Ruta("Maestro_ERR_08_no_es_excel.xlsx"));
            try
            {
                MaestroExcel.LeerExcel(datos);
                Assert.Fail("Debía lanzar InvalidDataException.");
            }
            catch (InvalidDataException ex)
            {
                Assert.AreEqual(MaestroExcel.MensajeNoEsExcel, ex.Message);
            }
        }

        // El .xlsx escrito a mano es un libro válido para otra librería (ClosedXML, sobre el SDK de OpenXML).
        [TestMethod, TestCategory(Categoria)]
        public void Maestro01_SeAbreConClosedXml_800FilasMasCabecera()
        {
            using (var libro = new XLWorkbook(Ruta("Maestro_01_valido.xlsx")))
            {
                IXLWorksheet hoja = libro.Worksheet("Articulos");
                Assert.AreEqual(801, hoja.LastRowUsed().RowNumber());
                Assert.AreEqual(3, hoja.LastColumnUsed().ColumnNumber());
                CollectionAssert.AreEqual(new[] { "CodProd", "Descripcion", "Peso" },
                    hoja.Row(1).Cells(1, 3).Select(c => c.GetString()).ToArray());
                IXLCell cero = hoja.Column(1).CellsUsed().Single(c => c.GetString() == "0042");
                Assert.AreEqual(XLDataType.Text, cero.DataType);
                Assert.AreEqual(XLDataType.Number, hoja.Cell(2, 3).DataType);
            }
        }

        // ---------- RowData ----------

        private static ValidacionRowData ValidarCsv(string fichero)
        {
            using (var flujo = File.OpenRead(Ruta(fichero))) return RowDataCsv.Validar(flujo, CancellationToken.None);
        }

        private static List<FilaRowData> FilasCsv(string fichero)
        {
            using (var flujo = File.OpenRead(Ruta(fichero))) return RowDataCsv.Filas(flujo).ToList();
        }

        private static List<FilaRowData> CsvCorrecto(string fichero, int lineas)
        {
            ValidacionRowData v = ValidarCsv(fichero);
            Assert.IsTrue(v.Correcta, fichero + ": " + v.MensajeError);
            Assert.AreEqual(lineas, v.FilasValidas, fichero);
            List<FilaRowData> filas = FilasCsv(fichero);
            Assert.AreEqual(lineas, filas.Count, fichero);
            return filas;
        }

        // Códigos que no cruzarían con el maestro (como la BD: sin espacios y sin distinguir mayúsculas).
        private static List<string> SinMaestro(IEnumerable<FilaRowData> filas, HashSet<string> maestro)
        {
            var ci = new HashSet<string>(maestro, StringComparer.OrdinalIgnoreCase);
            return filas.Select(f => f.CodProd).Where(c => !ci.Contains(c.Trim())).ToList();
        }

        [TestMethod, TestCategory(Categoria)]
        public void RowData01_Grande_ValidoYCoherenteConElMaestro01()
        {
            HashSet<string> maestro = CodigosMaestro01();
            List<FilaRowData> filas = CsvCorrecto("RowData_01_valido_grande.csv", LineasRowData01);
            Assert.AreEqual(PedidosRowData01, filas.Select(f => f.Pedido).Distinct().Count());

            List<string> fuera = SinMaestro(filas, maestro);
            Assert.AreEqual(DescartesRowData01, fuera.Count, "líneas que se descartarán al Actualizar");
            Assert.IsTrue(fuera.All(c => c.StartsWith("XXX", StringComparison.Ordinal)), "solo los XXX no están en el maestro");
            // Los demás códigos están escritos exactamente igual que en el maestro.
            Assert.IsTrue(filas.Where(f => !f.CodProd.StartsWith("XXX", StringComparison.Ordinal)).All(f => maestro.Contains(f.CodProd)));

            var usados = new HashSet<string>(filas.Select(f => f.CodProd));
            foreach (string e in Especiales) Assert.IsTrue(usados.Contains(e), "falta el especial " + e);
            Assert.IsTrue(filas.All(f => f.Fecha.Year == 2023));
            Assert.AreEqual(12, filas.Select(f => f.Fecha.Month).Distinct().Count());
            int negativas = filas.Count(f => f.Cantidad < 0);
            Assert.IsTrue(negativas > 5000 && negativas < 15000, "devoluciones ~1 %: " + negativas);
            Assert.IsTrue(filas.All(f => f.Cantidad != 0 && f.Cantidad >= -20 && f.Cantidad <= 200));
            Assert.IsTrue(filas.GroupBy(f => f.Pedido).All(g => g.Count() <= 12 && g.Select(f => f.Fecha).Distinct().Count() == 1));
            long bytes = new FileInfo(Ruta("RowData_01_valido_grande.csv")).Length;
            Assert.IsTrue(bytes > 30L * 1000 * 1000 && bytes < 35L * 1024 * 1024, "tamaño " + bytes);
        }

        [TestMethod, TestCategory(Categoria)]
        public void RowData02y03_Validos_CoherentesConElMaestro01()
        {
            HashSet<string> maestro = CodigosMaestro01();
            List<FilaRowData> f02 = CsvCorrecto("RowData_02_valido_pequeno.csv", 2000);
            Assert.AreEqual(243, f02.Select(f => f.Pedido).Distinct().Count());
            List<string> fuera02 = SinMaestro(f02, maestro);
            Assert.AreEqual(15, fuera02.Count);
            Assert.IsTrue(fuera02.All(c => c.StartsWith("XXX", StringComparison.Ordinal)));

            List<FilaRowData> f03 = CsvCorrecto("RowData_03_valido_20000.csv", 20000);
            Assert.AreEqual(2471, f03.Select(f => f.Pedido).Distinct().Count());
            Assert.AreEqual(0, SinMaestro(f03, maestro).Count);
        }

        [TestMethod, TestCategory(Categoria)]
        public void RowData04_FormatosTolerados_300LineasValidas()
        {
            byte[] bytes = File.ReadAllBytes(Ruta("RowData_04_formatos_toleradas.csv"));
            Assert.IsFalse(bytes.Contains((byte)'\r'), "finales de línea LF");
            List<FilaRowData> filas = CsvCorrecto("RowData_04_formatos_toleradas.csv", 300);
            Assert.AreEqual(0, SinMaestro(filas, CodigosMaestro01()).Count);
            Assert.IsTrue(filas.Any(f => f.Pedido.Contains(";")), "';' dentro de comillas");
            Assert.IsTrue(filas.All(f => f.CodProd == f.CodProd.Trim() && !f.CodProd.Contains("\"")));
            Assert.IsTrue(filas.All(f => f.Cantidad > 0));
        }

        [TestMethod, TestCategory(Categoria)]
        public void RowData05a07_Codificaciones_LeenLasTildesYCruzanConElMaestro01()
        {
            HashSet<string> maestro = CodigosMaestro01();
            List<string> referencia = null;
            foreach (string fichero in new[] { "RowData_05_ANSI_tildes.csv", "RowData_06_UTF8_tildes.csv", "RowData_07_UTF16_tildes.csv" })
            {
                List<FilaRowData> filas = CsvCorrecto(fichero, 200);
                Assert.AreEqual(0, filas.Count(f => !maestro.Contains(f.CodProd)), fichero + ": códigos que no cruzan");
                foreach (string c in new[] { "CAÑA01", "PIÑA02", "ÁCIDO03", "CAFÉ09", "MUÑECA10" })
                    Assert.IsTrue(filas.Any(f => f.CodProd == c), fichero + " no contiene " + c);
                Assert.IsTrue(filas.All(f => f.Pedido.StartsWith("AÑO23-", StringComparison.Ordinal)), fichero);
                Assert.AreEqual(50, filas.Select(f => f.Pedido).Distinct().Count(), fichero);
                var actual = filas.Select(f => f.Linea + "|" + f.Fecha.ToString("yyyy-MM-dd") + "|" + f.Pedido + "|" + f.CodProd + "|" + f.Cantidad).ToList();
                if (referencia == null) referencia = actual;
                else CollectionAssert.AreEqual(referencia, actual, fichero + ": mismo contenido que el ANSI");
            }
            byte[] ansi = File.ReadAllBytes(Ruta("RowData_05_ANSI_tildes.csv"));
            byte[] utf8 = File.ReadAllBytes(Ruta("RowData_06_UTF8_tildes.csv"));
            byte[] utf16 = File.ReadAllBytes(Ruta("RowData_07_UTF16_tildes.csv"));
            Assert.AreEqual((byte)'D', ansi[0], "ANSI sin BOM");
            Assert.AreEqual((byte)'D', utf8[0], "UTF-8 sin BOM");
            Assert.IsTrue(utf16[0] == 0xFF && utf16[1] == 0xFE, "UTF-16 LE con BOM");
            Assert.AreEqual(1252, RowDataCsv.DetectarCodificacion(new MemoryStream(ansi)).CodePage, "el ANSI se detecta como Windows-1252");
            Assert.AreEqual(65001, RowDataCsv.DetectarCodificacion(new MemoryStream(utf8)).CodePage, "el UTF-8 sin BOM se detecta como UTF-8");
        }

        private static readonly Dictionary<string, string> ErroresRowData = new Dictionary<string, string>
        {
            ["RowData_ERR_01_fechas.csv"] = PrefijoRowData +
                "Línea 3: la fecha «2023-01-01»" + Fecha + "; Línea 5: la fecha «01-01-2023»" + Fecha + "; " +
                "Línea 6: la fecha «31/02/2023»" + Fecha + "; Línea 8: la fecha «01/13/2023»" + Fecha + "; " +
                "Línea 9: la fecha «»" + Fecha + "; Línea 10: la fecha «01/01/2023 10:30»" + Fecha + ".",
            ["RowData_ERR_02_cantidades.csv"] = PrefijoRowData +
                "Línea 3: la cantidad «1,5»" + Cantidad + "; Línea 4: la cantidad «1.5»" + Cantidad + "; " +
                "Línea 5: la cantidad «abc»" + Cantidad + "; Línea 6: la cantidad «»" + Cantidad + "; " +
                "Línea 7: la cantidad «2147483648»" + Cantidad + ".",
            ["RowData_ERR_03_columnas.csv"] = PrefijoRowData +
                "Línea 3" + Columnas + "3; Línea 5" + Columnas + "5; Línea 6" + Columnas + "1.",
            ["RowData_ERR_04_vacios_y_largos.csv"] = PrefijoRowData +
                "Línea 3: el número de pedido está vacío; Línea 4: el código de producto está vacío; " +
                "Línea 5: el número de pedido supera los 50 caracteres; Línea 6: el código de producto supera los 50 caracteres.",
            ["RowData_ERR_05_vacio.csv"] = RowDataCsv.MensajeSinDatos,
            ["RowData_ERR_06_solo_cabecera.csv"] = RowDataCsv.MensajeSinDatos,
            ["RowData_ERR_07_error_tardio_20000.csv"] = PrefijoRowData + "Línea 15000: la fecha «31/04/2023»" + Fecha + ".",
            ["RowData_ERR_08_mas_de_10_errores.csv"] = PrefijoRowData +
                "Línea 3: la cantidad «x»" + Cantidad + "; Línea 5: la fecha «2023/01/01»" + Fecha + "; " +
                "Línea 7: la cantidad «x»" + Cantidad + "; Línea 9: la fecha «2023/01/01»" + Fecha + "; " +
                "Línea 11: la cantidad «x»" + Cantidad + "; Línea 13: la fecha «2023/01/01»" + Fecha + "; " +
                "Línea 15: la cantidad «x»" + Cantidad + "; Línea 17: la fecha «2023/01/01»" + Fecha + "; " +
                "Línea 19: la cantidad «x»" + Cantidad + "; Línea 21: la fecha «2023/01/01»" + Fecha + " (y 5 más).",
            ["RowData_ERR_09_linea_demasiado_larga.csv"] = PrefijoRowData + "Línea 3: es demasiado larga (más de 65.536 caracteres).",
            ["RowData_ERR_10_comilla_sin_cerrar.csv"] = PrefijoRowData + "Línea 4" + Columnas + "2.",
        };

        [TestMethod, TestCategory(Categoria)]
        public void RowDataErr_FallanConElMensajeEsperado()
        {
            foreach (var caso in ErroresRowData)
            {
                ValidacionRowData v = ValidarCsv(caso.Key);
                Assert.IsFalse(v.Correcta, caso.Key);
                Assert.AreEqual(caso.Value, v.MensajeError, caso.Key);
            }
            Assert.AreEqual(0, new FileInfo(Ruta("RowData_ERR_05_vacio.csv")).Length);
            Assert.AreEqual(15, ValidarCsv("RowData_ERR_08_mas_de_10_errores.csv").TotalErrores);
        }

        // Todo o nada: el único error está casi al final y las 19.999 líneas anteriores y posteriores son válidas.
        [TestMethod, TestCategory(Categoria)]
        public void RowDataErr07_ErrorTardio_UnSoloErrorEntre20000Lineas()
        {
            ValidacionRowData v = ValidarCsv("RowData_ERR_07_error_tardio_20000.csv");
            Assert.AreEqual(1, v.TotalErrores);
            Assert.AreEqual(19999, v.FilasValidas);
            Assert.IsFalse(v.Correcta);
        }
    }
}
