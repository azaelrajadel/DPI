using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ClosedXML.Excel;
using DPI.Models.Clases;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Utilidades comunes de las pruebas de estructura de las importaciones (maestro Excel y RowData CSV).
    // Cada importacion se hace por el mismo camino que la aplicacion: IS_Articulo.Para(id).StartImport(bytes)
    // e IS_RowData.Para(id).StartImport(ruta), en segundo plano, esperando al final.
    internal static class AyudaImport
    {
        public const string Prefijo = "__ayuda__";
        // Carpeta de los CSV temporales de las pruebas (se borra al terminar la clase).
        public const string CarpetaSql = @"C:\Users\Public\dpi_test_import_ayuda";

        public static readonly Encoding Utf8SinBom = new UTF8Encoding(false);
        public static readonly Encoding Utf8ConBom = new UTF8Encoding(true);
        public static readonly Encoding Ansi = Encoding.GetEncoding(1252);

        private static string Cadena => ConfigurationManager.ConnectionStrings["DPI"].ConnectionString;

        // ---------- Proyectos ----------

        public static int CrearProyecto()
        {
            using (var c = new SqlConnection(Cadena))
            {
                c.Open();
                using (var cmd = new SqlCommand("INSERT INTO dbo.Proyecto (nombre, cliente, fecha, idUsuario) OUTPUT INSERTED.idProyecto VALUES (@n, 'test', GETDATE(), 'u-test-ayuda')", c))
                {
                    cmd.Parameters.AddWithValue("@n", Prefijo);
                    return (int)cmd.ExecuteScalar();
                }
            }
        }

        public static void EliminarProyecto(int idProyecto)
        {
            Ejecutar("EXEC dbo.sp_EliminarProyecto @p0", idProyecto);
            IS_Articulo.Quitar(idProyecto);
            IS_RowData.Quitar(idProyecto);
        }

        public static void Ejecutar(string sql, params object[] p)
        {
            using (var c = new SqlConnection(Cadena))
            {
                c.Open();
                using (var cmd = new SqlCommand(sql, c))
                {
                    cmd.CommandTimeout = 120;
                    for (int i = 0; i < p.Length; i++) cmd.Parameters.AddWithValue("@p" + i, p[i]);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        // Filas de una consulta como cadenas "v1|v2|..." (NULL -> "NULL").
        public static List<string> Filas(string sql, params object[] p)
        {
            var r = new List<string>();
            using (var c = new SqlConnection(Cadena))
            {
                c.Open();
                using (var cmd = new SqlCommand(sql, c))
                {
                    for (int i = 0; i < p.Length; i++) cmd.Parameters.AddWithValue("@p" + i, p[i]);
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                        {
                            var v = new string[rd.FieldCount];
                            for (int i = 0; i < rd.FieldCount; i++)
                                v[i] = rd.IsDBNull(i) ? "NULL" : (rd.GetValue(i) is DateTime d ? d.ToString("yyyy-MM-dd") : Convert.ToString(rd.GetValue(i), System.Globalization.CultureInfo.InvariantCulture));
                            r.Add(string.Join("|", v));
                        }
                }
            }
            return r;
        }

        public static void CrearArticulo(int idProyecto, string codigo, int peso = 1)
        {
            Ejecutar("INSERT INTO dbo.Articulo (codigo, descripcion, peso, ventas, ordenes, ubicacion, idProyecto) VALUES (@p1, 'previo', @p2, 0, 0, 0, @p0)", idProyecto, codigo, peso);
        }

        public static void CrearRowData(int idProyecto, string pedido, string codProd, int cantidad = 1)
        {
            Ejecutar("INSERT INTO dbo.RowData (pedido, codProd, fecha, cantidad, idProyecto) VALUES (@p1, @p2, '20200101', @p3, @p0)", idProyecto, pedido, codProd, cantidad);
        }

        public static List<string> Articulos(int idProyecto)
        {
            return Filas("SELECT codigo, descripcion, peso FROM dbo.Articulo WHERE idProyecto = @p0 ORDER BY id", idProyecto);
        }

        public static List<string> RowData(int idProyecto)
        {
            return Filas("SELECT fecha, pedido, codProd, cantidad FROM dbo.RowData WHERE idProyecto = @p0 ORDER BY linea", idProyecto);
        }

        public static int Contar(string tabla, int idProyecto)
        {
            return int.Parse(Filas("SELECT COUNT(*) FROM dbo." + tabla + " WHERE idProyecto = @p0", idProyecto).Single());
        }

        // ---------- Excel (ClosedXML) ----------

        // Libro con una hoja por elemento: cada hoja es una lista de filas; null = celda vacia.
        // string -> texto; numeros -> celda numerica.
        public static byte[] Xlsx(params object[][][] hojas)
        {
            return Xlsx(hojas.Select((h, i) => Tuple.Create("Hoja" + (i + 1), h)).ToArray());
        }

        public static byte[] Xlsx(params Tuple<string, object[][]>[] hojas)
        {
            using (var wb = new XLWorkbook())
            {
                foreach (var h in hojas)
                {
                    var ws = wb.Worksheets.Add(h.Item1);
                    for (int f = 0; f < h.Item2.Length; f++)
                    {
                        object[] fila = h.Item2[f];
                        if (fila == null) continue;
                        for (int c = 0; c < fila.Length; c++)
                            Poner(ws.Cell(f + 1, c + 1), fila[c]);
                    }
                }
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    return ms.ToArray();
                }
            }
        }

        public static void Poner(IXLCell celda, object v)
        {
            if (v == null) return;
            if (v is string s) celda.Value = s;
            else celda.Value = Convert.ToDouble(v);
        }

        public static object[] F(params object[] v) { return v; }

        // ---------- Importaciones ----------

        public class Resultado
        {
            public string Status;
            public int TotalLineas;
            public List<string> Filas;
            public List<string> Pedidos;
            public List<string> Ventas;
            public List<string> EstadoAntes;   // RowData y calculados antes de importar
            public List<string> Estado;        // RowData y calculados justo despues de importar
            public string[] Avisos;            // avisos del estado final (solo maestro)
            public int Progress;               // progreso del estado final (solo maestro)
            public override string ToString()
            {
                return "Status=[" + Status + "] Total=" + TotalLineas + " Filas=" + Filas.Count + ": " + string.Join(" ; ", Filas.Take(12));
            }
        }

        private static void EsperarFin(ImportService s)
        {
            var reloj = Stopwatch.StartNew();
            while (s.EnCurso)
            {
                if (reloj.Elapsed > TimeSpan.FromSeconds(120)) Assert.Fail("la importacion no termina");
                Thread.Sleep(100);
            }
        }

        public static Resultado ImportarMaestro(int idProyecto, byte[] xlsx)
        {
            var s = IS_Articulo.Para(idProyecto);
            string id = s.StartImport(xlsx);
            Assert.IsNotNull(id);
            EsperarFin(s);
            var st = s.GetImportStatus(id);
            return new Resultado { Status = st.Status, TotalLineas = st.TotalLineas, Filas = Articulos(idProyecto), Avisos = st.Avisos, Progress = st.Progress, Estado = Estado(idProyecto) };
        }

        // Con conBom (o Utf8ConBom) el fichero empieza por el BOM de la codificacion.
        public static Resultado ImportarCsv(int idProyecto, string texto, Encoding codificacion = null, bool conBom = false)
        {
            codificacion = codificacion ?? Utf8SinBom;
            byte[] bom = conBom || codificacion == Utf8ConBom ? codificacion.GetPreamble() : new byte[0];
            return ImportarCsv(idProyecto, bom.Concat(codificacion.GetBytes(texto)).ToArray());
        }

        public static Resultado ImportarCsv(int idProyecto, byte[] bytes)
        {
            string csv = EscribirCsv(idProyecto, bytes);
            var s = IS_RowData.Para(idProyecto);
            string id = s.StartImport(csv);
            Assert.IsNotNull(id);
            EsperarFin(s);
            Assert.IsFalse(File.Exists(csv), "el CSV debe borrarse al terminar");
            var st = s.GetImportStatus(id);
            return new Resultado { Status = st.Status, TotalLineas = st.TotalLineas, Filas = RowData(idProyecto), Estado = Estado(idProyecto) };
        }

        // Fichero temporal con el nombre que usa la aplicacion (<id>_<guid>_Rowdata.csv).
        public static string EscribirCsv(int idProyecto, byte[] bytes)
        {
            Directory.CreateDirectory(CarpetaSql);
            string csv = ArchivosImportacion.RutaTemporal(CarpetaSql, idProyecto, "Rowdata.csv");
            File.WriteAllBytes(csv, bytes);
            return csv;
        }

        // Una fila en cada tabla de calculados del proyecto (con el primer y el ultimo articulo del maestro) y el marcador
        // de actualizacion completa, como tras Actualizar.
        public static void CrearCalculados(int idProyecto)
        {
            Ejecutar(@"DECLARE @a int = (SELECT MIN(id) FROM dbo.Articulo WHERE idProyecto = @p0), @b int = (SELECT MAX(id) FROM dbo.Articulo WHERE idProyecto = @p0);
                INSERT INTO dbo.Pedido (fecha, idArticulo, cantidad, codigo, idProyecto) VALUES ('20200102', @a, 7, 'PC1', @p0);
                INSERT INTO dbo.CalcIncidenciaConjunta (idArticuloA, idArticuloB, cantidad, idProyecto) VALUES (@a, @b, 5, @p0);
                INSERT INTO dbo.IndicadoresRelMixtas (idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia, idProyecto) VALUES (@a, 'ra', @b, 'rb', 3, 2, @p0);
                INSERT INTO dbo.IndicadoresTop20 (id, descripcion, ventas, idProyecto) VALUES (@a, 'top', 11, @p0);
                UPDATE dbo.Proyecto SET actualizacionCompleta = 1 WHERE idProyecto = @p0;", idProyecto);
        }

        // RowData y calculados del proyecto, para comparar antes y despues (todo o nada).
        public static List<string> Estado(int idProyecto)
        {
            var r = new List<string>();
            r.AddRange(RowData(idProyecto).Select(f => "RowData " + f));
            r.AddRange(Filas("SELECT P.codigo, P.fecha, A.codigo, P.cantidad FROM dbo.Pedido P JOIN dbo.Articulo A ON A.id = P.idArticulo WHERE P.idProyecto = @p0 ORDER BY P.id", idProyecto).Select(f => "Pedido " + f));
            r.AddRange(Filas("SELECT idArticuloA, idArticuloB, cantidad FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @p0 ORDER BY idArticuloA, idArticuloB", idProyecto).Select(f => "Calc " + f));
            r.AddRange(Filas("SELECT idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @p0 ORDER BY idArticuloA", idProyecto).Select(f => "RelMixtas " + f));
            r.AddRange(Filas("SELECT id, descripcion, ventas FROM dbo.IndicadoresTop20 WHERE idProyecto = @p0 ORDER BY id", idProyecto).Select(f => "Top20 " + f));
            return r;
        }

        // Lo que hace "Ubicar" antes de optimizar: Pedido desde RowData (vPedidos) y ventas/ordenes del maestro.
        public static void Procesar(int idProyecto)
        {
            Ejecutar("EXEC dbo.TransfRowDataToPedidos @p0", idProyecto);
            Ejecutar("EXEC dbo.sp_ActualizarVentasYPedidos @p0", idProyecto);
        }

        public static List<string> Pedidos(int idProyecto)
        {
            return Filas("SELECT P.codigo, P.fecha, A.codigo, P.cantidad FROM dbo.Pedido P JOIN dbo.Articulo A ON A.id = P.idArticulo WHERE P.idProyecto = @p0 ORDER BY P.codigo, A.codigo, P.fecha", idProyecto);
        }

        public static List<string> Ventas(int idProyecto)
        {
            return Filas("SELECT codigo, ventas, ordenes FROM dbo.Articulo WHERE idProyecto = @p0 ORDER BY id", idProyecto);
        }

        public static void LimpiarCarpetaSql()
        {
            try { if (Directory.Exists(CarpetaSql)) Directory.Delete(CarpetaSql, true); }
            catch (IOException) { }
        }
    }

    // Fija la estructura que aceptan las importaciones (verificada con ficheros reales; ver
    // docs/superpowers/ayuda/verificacion-importaciones.md). Si una prueba falla, el comportamiento ha cambiado:
    // revisar el manual de usuario.
    [TestClass]
    public class ImportacionEstructuraTests
    {
        private const string Previo = "PREV1|previo|1";
        private static readonly object[] Cab = { "CodProd", "Descripcion", "Peso" };
        private const string CabCsv = "Dia pedido;Pedido;CodProd;Unidades";

        // Estado de error de RowData con los errores de linea indicados (sin el punto final de cada uno).
        private static string ErrorLineas(string errores)
        {
            return "Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. " + errores + ".";
        }

        private const string ErrorSinDatos = "Error: El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).";

        // Estado de error del maestro con los errores de fila indicados (sin el punto final de cada uno).
        private static string ErrorFilas(string errores)
        {
            return "Error: El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. " + errores + ".";
        }

        private static string ErrorHoja(string hoja)
        {
            return "Error: La hoja «" + hoja + "» no tiene las columnas obligatorias CodProd, Descripcion y Peso.";
        }

        private static string ErrorDuplicados(string codigos)
        {
            return "Error: El maestro contiene códigos de artículo duplicados: " + codigos + ". No se ha importado nada; el maestro anterior se mantiene.";
        }

        private const string ErrorSinArticulos = "Error: El archivo no contiene artículos.";
        private const string ErrorNoEsExcel = "Error: El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).";

        [ClassCleanup]
        public static void Limpiar()
        {
            AyudaImport.LimpiarCarpetaSql();
        }

        // Proyecto nuevo con un maestro previo (PREV1), un RowData previo (PREV) y una fila en cada tabla de
        // calculados: importa el Excel y devuelve estado, avisos, maestro resultante y RowData/calculados antes y despues.
        private static AyudaImport.Resultado Maestro(byte[] xlsx)
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                AyudaImport.CrearArticulo(p, "PREV1");
                AyudaImport.CrearRowData(p, "PREV", "PREV", 9);
                AyudaImport.CrearCalculados(p);
                var antes = AyudaImport.Estado(p);
                var r = AyudaImport.ImportarMaestro(p, xlsx);
                r.EstadoAntes = antes;
                return r;
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        private static AyudaImport.Resultado Maestro(params object[][] filas)
        {
            return Maestro(AyudaImport.Xlsx(filas));
        }

        // Error en el maestro: todo o nada, el maestro, el RowData y los calculados quedan exactamente como estaban.
        private static void ErrorYMaestroIntacto(AyudaImport.Resultado r, string mensaje)
        {
            Assert.AreEqual(mensaje, r.Status);
            Assert.AreEqual(0, r.TotalLineas);
            Assert.AreEqual(0, r.Avisos.Length, "sin avisos en un error");
            CollectionAssert.AreEqual(new[] { Previo }, r.Filas, "todo o nada: el maestro anterior debe quedar intacto");
            Assert.AreEqual(1 + 4, r.EstadoAntes.Count, "datos previos: RowData PREV y una fila por tabla de calculados");
            CollectionAssert.AreEqual(r.EstadoAntes, r.Estado, "todo o nada (calculados): " + string.Join(" ; ", r.Estado));
        }

        // Importacion correcta sin avisos: el maestro es el del libro, los calculados se borran y el RowData se conserva.
        private static void Completado(AyudaImport.Resultado r, params string[] filas)
        {
            CompletadoConAvisos(r, new string[0], filas);
        }

        private static void CompletadoConAvisos(AyudaImport.Resultado r, string[] avisos, params string[] filas)
        {
            Assert.AreEqual("Completado", r.Status, r.ToString());
            Assert.AreEqual(filas.Length, r.TotalLineas);
            CollectionAssert.AreEqual(filas, r.Filas, string.Join(" ; ", r.Filas));
            CollectionAssert.AreEqual(avisos, r.Avisos, string.Join(" ; ", r.Avisos));
            CollectionAssert.AreEqual(new[] { "RowData 2020-01-01|PREV|PREV|9" }, r.Estado, "se borran los calculados y se conserva el RowData");
        }

        // Proyecto nuevo con maestro (A1, A2 por defecto), un RowData previo (PREV) y una fila en cada tabla de
        // calculados: importa el CSV y guarda el estado antes y despues.
        private static AyudaImport.Resultado RowData(string texto, Encoding codificacion = null, string[] maestro = null, bool procesar = false, bool conBom = false)
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                PrepararDatosPrevios(p, maestro);
                var antes = AyudaImport.Estado(p);
                var r = AyudaImport.ImportarCsv(p, texto, codificacion, conBom);
                r.EstadoAntes = antes;
                if (procesar)
                {
                    AyudaImport.Procesar(p);
                    r.Pedidos = AyudaImport.Pedidos(p);
                    r.Ventas = AyudaImport.Ventas(p);
                }
                return r;
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        private static void PrepararDatosPrevios(int p, string[] maestro = null)
        {
            foreach (string m in maestro ?? new[] { "A1", "A2" }) AyudaImport.CrearArticulo(p, m);
            AyudaImport.CrearRowData(p, "PREV", "PREV", 9);
            AyudaImport.CrearCalculados(p);
        }

        private static string Csv(params string[] lineas)
        {
            return CabCsv + "\r\n" + string.Join("", lineas.Select(l => l + "\r\n"));
        }

        // Error en RowData: todo o nada, el RowData y los calculados anteriores quedan exactamente como estaban.
        private static void ErrorYDatosIntactos(AyudaImport.Resultado r, string mensaje)
        {
            Assert.AreEqual(mensaje, r.Status);
            Assert.AreEqual(0, r.TotalLineas);
            Assert.AreEqual(1 + 4, r.EstadoAntes.Count, "datos previos: RowData PREV y una fila por tabla de calculados");
            CollectionAssert.AreEqual(r.EstadoAntes, r.Estado, "todo o nada: " + string.Join(" ; ", r.Estado));
        }

        // Importacion correcta: TotalLineas = filas insertadas, el RowData es el del fichero y los calculados se borran.
        private static void RowDataCompletado(AyudaImport.Resultado r, params string[] filas)
        {
            Assert.AreEqual("Completado", r.Status, r.ToString());
            Assert.AreEqual(filas.Length, r.TotalLineas);
            CollectionAssert.AreEqual(filas, r.Filas, string.Join(" ; ", r.Filas));
            CollectionAssert.AreEqual(filas.Select(f => "RowData " + f).ToList(), r.Estado, "los calculados se borran");
        }

        // ================= MAESTRO (Excel) =================
        // Validacion completa del libro sin tocar la BD (MaestroExcel: columnas por NOMBRE en cada hoja, filas con hoja
        // y fila de Excel, duplicados) y, sin errores, una transaccion que borra calculados y maestro e inserta todo.

        [TestMethod, TestCategory("BD")]
        public void Maestro_TresColumnas_SustituyeElMaestro()
        {
            Completado(Maestro(Cab, AyudaImport.F("A1", "uno", 1), AyudaImport.F("A2", "dos", 2), AyudaImport.F("A3", "tres", 3)),
                "A1|uno|1", "A2|dos|2", "A3|tres|3");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_ColumnasExtraYEnOtroOrden_SeLeenPorNombre()
        {
            Completado(Maestro(AyudaImport.F("Familia", "Peso", "Otra", "Descripcion", "X", "CodProd", "Y"),
                               AyudaImport.F("f", 5, "o", "uno", "x", "A1", "y"),
                               AyudaImport.F("f", 6, "o", "dos", "x", "A2", "y")),
                "A1|uno|5", "A2|dos|6");
            Completado(Maestro(AyudaImport.F("Descripcion", "CodProd", "Peso"), AyudaImport.F("desc A1", "A1", 1)), "A1|desc A1|1");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_CabeceraFaltaOMalEscrita_ErrorConLaHojaYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(AyudaImport.F("CodProd", "Descripcion"), AyudaImport.F("A1", "uno")), ErrorHoja("Hoja1"));
            ErrorYMaestroIntacto(Maestro(AyudaImport.F("CodProd", "Descrip", "Peso"), AyudaImport.F("A1", "uno", 1)), ErrorHoja("Hoja1"));
            // La cabecera debe estar en la fila 1 (un titulo encima la desplaza).
            ErrorYMaestroIntacto(Maestro(AyudaImport.F("Maestro de articulos"), Cab, AyudaImport.F("A1", "uno", 1)), ErrorHoja("Hoja1"));
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_CabeceraSinDistinguirMayusculasEspaciosNiTilde()
        {
            Completado(Maestro(AyudaImport.F("codprod", "Descripcion", "Peso"), AyudaImport.F("A1", "uno", 1)), "A1|uno|1");
            Completado(Maestro(AyudaImport.F("CODPROD", "DESCRIPCION", "PESO"), AyudaImport.F("A1", "uno", 1)), "A1|uno|1");
            Completado(Maestro(AyudaImport.F(" CodProd", "Descripción", "Peso "), AyudaImport.F("A1", "uno", 1)), "A1|uno|1");
        }

        // Cambio deliberado: antes se redondeaba al par (0,5 -> 0; 2,5 -> 2); ahora al mas proximo alejandose del cero.
        [TestMethod, TestCategory("BD")]
        public void Maestro_PesoDecimal_SeRedondeaAlMasProximo_YSeAvisa()
        {
            CompletadoConAvisos(Maestro(Cab, AyudaImport.F("A1", "a", 0.33), AyudaImport.F("A2", "b", 2.5), AyudaImport.F("A3", "c", 524.6),
                                             AyudaImport.F("A4", "d", 0.5), AyudaImport.F("A5", "e", 1.5), AyudaImport.F("A6", "f", 3.5),
                                             AyudaImport.F("A7", "g", 2.7), AyudaImport.F("A8", "h", "2.5"), AyudaImport.F("A9", "i", 0)),
                new[]
                {
                    "8 artículos tenían un peso con decimales y se han redondeado al entero más próximo.",
                    "2 artículos han quedado con peso 0."
                },
                "A1|a|0", "A2|b|3", "A3|c|525", "A4|d|1", "A5|e|2", "A6|f|4", "A7|g|3", "A8|h|3", "A9|i|0");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_PesoNoValido_ErrorConHojaYFilaYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", 1), AyudaImport.F("A2", "b", "abc")), ErrorFilas("Hoja «Hoja1», fila 3: el peso «abc» no es un número"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", "2,5")), ErrorFilas("Hoja «Hoja1», fila 2: el peso «2,5» no es un número"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", 1), AyudaImport.F("A2", "b", null)), ErrorFilas("Hoja «Hoja1», fila 3: el peso está vacío"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", 3000000000d)), ErrorFilas("Hoja «Hoja1», fila 2: el peso «3000000000» es demasiado grande"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", -3)), ErrorFilas("Hoja «Hoja1», fila 2: el peso no puede ser negativo"));
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_PesoTextoNumerico_SeAcepta()
        {
            Completado(Maestro(Cab, AyudaImport.F("A1", "a", "5")), "A1|a|5");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_FilasVacias_SeIgnoranEnCualquierPosicion()
        {
            Completado(Maestro(Cab, AyudaImport.F("A1", "a", 1), null, AyudaImport.F("A3", "c", 3)), "A1|a|1", "A3|c|3");
            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Hoja1");
                for (int c = 0; c < 3; c++) AyudaImport.Poner(ws.Cell(1, c + 1), Cab[c]);
                AyudaImport.Poner(ws.Cell(2, 1), "A1"); AyudaImport.Poner(ws.Cell(2, 2), "a"); AyudaImport.Poner(ws.Cell(2, 3), 1);
                ws.Range(3, 1, 5, 3).Style.Fill.BackgroundColor = XLColor.Yellow; // filas vacias con formato al final
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    Completado(Maestro(ms.ToArray()), "A1|a|1");
                }
            }
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_CodigoNumericoYEspacios_SeGuardaComoTextoDelNumeroRecortado()
        {
            // El texto "0002" conserva los ceros; el numero 2 se guarda "2"; los decimales con la coma de la cultura
            // del servidor (es-ES) y los numeros muy grandes en notacion cientifica (como antes). Los espacios se recortan.
            Completado(Maestro(Cab, AyudaImport.F(2, "num 2", 1), AyudaImport.F("0002", "texto 0002", 1), AyudaImport.F(12345678901d, "num grande", 1),
                               AyudaImport.F(2.5, "num 2.5", 1), AyudaImport.F(1e20, "num 1e20", 1), AyudaImport.F("  A1 ", " desc ", 1)),
                "2|num 2|1", "0002|texto 0002|1", "12345678901|num grande|1", "2,5|num 2.5|1", "1E+20|num 1e20|1", "A1|desc|1");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_DuplicadosPorMayusculasOEspacios_ErrorYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", "a", 1), AyudaImport.F("a1", "b", 1)), ErrorDuplicados("A1"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("B1", "a", 1), AyudaImport.F("B1 ", "b", 1)), ErrorDuplicados("B1"));
            // Los espacios iniciales tambien se recortan (antes " C1" era otro codigo).
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("C1", "a", 1), AyudaImport.F(" C1", "b", 1)), ErrorDuplicados("C1"));
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_Tilde_SonCodigosDistintos()
        {
            Completado(Maestro(Cab, AyudaImport.F("PEÑA", "a", 1), AyudaImport.F("PENA", "b", 1), AyudaImport.F("CAFÉ", "c", 1), AyudaImport.F("CAFE", "d", 1)),
                "PEÑA|a|1", "PENA|b|1", "CAFÉ|c|1", "CAFE|d|1");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_VariasHojas()
        {
            Completado(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { Cab, AyudaImport.F("B1", "b", 2) })), "A1|a|1", "B1|b|2");
            Completado(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new object[0][])), "A1|a|1");
            ErrorYMaestroIntacto(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { Cab, AyudaImport.F("a1 ", "b", 2) })), ErrorDuplicados("A1"));
            ErrorYMaestroIntacto(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { AyudaImport.F("Notas"), AyudaImport.F("texto") })),
                ErrorHoja("Hoja2"));
            Completado(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { AyudaImport.F("Peso", "CodProd", "Descripcion"), AyudaImport.F(7, "B1", "b") })),
                "A1|a|1", "B1|b|7");
            // Errores de fila con la hoja en la que estan.
            ErrorYMaestroIntacto(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { Cab, AyudaImport.F("B1", "b", 2), AyudaImport.F("B2", null, 2) })),
                ErrorFilas("Hoja «Hoja2», fila 3: la descripción está vacía"));
        }

        // Antes (DEFECTO corregido): las columnas se casaban por la posicion de la PRIMERA hoja y en una hoja con otro
        // orden codigo y descripcion se intercambiaban sin avisar. Ahora cada hoja se lee por nombre.
        [TestMethod, TestCategory("BD")]
        public void Maestro_HojaConColumnasEnOtroOrden_SeImportaBien()
        {
            Completado(Maestro(AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1) }, new[] { AyudaImport.F("Descripcion", "CodProd", "Peso"), AyudaImport.F("desc B1", "B1", 7) })),
                "A1|a|1", "B1|desc B1|7");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_Longitudes_Codigo50Descripcion100()
        {
            Completado(Maestro(Cab, AyudaImport.F(new string('X', 50), "a", 1)), new string('X', 50) + "|a|1");
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F(new string('X', 51), "a", 1)), ErrorFilas("Hoja «Hoja1», fila 2: el código supera los 50 caracteres"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", new string('d', 101), 1)), ErrorFilas("Hoja «Hoja1», fila 2: la descripción supera los 100 caracteres"));
            Completado(Maestro(Cab, AyudaImport.F("A1", new string('d', 100), 1)), "A1|" + new string('d', 100) + "|1");
            // Codigos de 11 a 50 caracteres: tambien caben en RowData (varchar(50)).
            Completado(Maestro(Cab, AyudaImport.F("ABCDEFGHIJK", "a", 1)), "ABCDEFGHIJK|a|1");
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_CodigoODescripcionVacios_ErrorConHojaYFilaYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F("A1", null, 1)), ErrorFilas("Hoja «Hoja1», fila 2: la descripción está vacía"));
            ErrorYMaestroIntacto(Maestro(Cab, AyudaImport.F(null, "a", 1)), ErrorFilas("Hoja «Hoja1», fila 2: el código está vacío"));
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_MasDe10Errores_SeMuestran10YCuantosMas()
        {
            var filas = new List<object[]> { Cab };
            for (int i = 0; i < 12; i++) filas.Add(AyudaImport.F("C" + i, "d", "x"));
            ErrorYMaestroIntacto(Maestro(filas.ToArray()),
                "Error: El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. " +
                string.Join("; ", Enumerable.Range(2, 10).Select(n => "Hoja «Hoja1», fila " + n + ": el peso «x» no es un número")) + " (y 2 más).");
        }

        // Antes un libro solo con la cabecera vaciaba el maestro y terminaba "Completado".
        [TestMethod, TestCategory("BD")]
        public void Maestro_SinArticulos_ErrorYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(new[] { Cab }), ErrorSinArticulos);
            ErrorYMaestroIntacto(Maestro(Cab, null, AyudaImport.F("", " ", null), AyudaImport.F("A1", null, null)), ErrorFilas("Hoja «Hoja1», fila 4: la descripción está vacía"));
            ErrorYMaestroIntacto(Maestro(AyudaImport.Xlsx(new[] { Cab }, new object[0][])), ErrorSinArticulos);
        }

        [TestMethod, TestCategory("BD")]
        public void Maestro_FicheroQueNoEsExcel_ErrorYMaestroIntacto()
        {
            ErrorYMaestroIntacto(Maestro(Encoding.UTF8.GetBytes("CodProd;Descripcion;Peso\r\nA1;a;1\r\n")), ErrorNoEsExcel);
            ErrorYMaestroIntacto(Maestro(new byte[0]), ErrorNoEsExcel);
        }

        // SqlBulkCopy con CheckConstraints: la FK del maestro al proyecto sigue siendo de confianza tras importar.
        [TestMethod, TestCategory("BD")]
        public void Maestro_ImportacionCorrecta_LaFKSigueDeConfianza()
        {
            Completado(Maestro(Cab, AyudaImport.F("A1", "a", 1)), "A1|a|1");
            CollectionAssert.AreEqual(new[] { "0|0" },
                AyudaImport.Filas("SELECT CAST(is_not_trusted AS int), CAST(is_disabled AS int) FROM sys.foreign_keys WHERE name = 'FK_Articulo_Proyecto'"));
        }

        // Mas de un lote de SqlBulkCopy (5.000): todas las filas, en orden, y progreso 100 al terminar.
        [TestMethod, TestCategory("BD")]
        public void Maestro_VariosLotes_10001Articulos()
        {
            var filas = new List<object[]> { Cab };
            for (int i = 1; i <= 10001; i++) filas.Add(AyudaImport.F("M" + i.ToString("D5"), "art " + i, i % 7 + 1));
            var r = Maestro(filas.ToArray());
            Assert.AreEqual("Completado", r.Status, r.ToString());
            Assert.AreEqual(100, r.Progress);
            Assert.AreEqual(10001, r.TotalLineas);
            Assert.AreEqual(10001, r.Filas.Count);
            Assert.AreEqual("M00001|art 1|2", r.Filas[0]);
            Assert.AreEqual("M05000|art 5000|3", r.Filas[4999]);
            Assert.AreEqual("M05001|art 5001|4", r.Filas[5000]);
            Assert.AreEqual("M10001|art 10001|6", r.Filas[10000]);
            Assert.AreEqual(0, r.Avisos.Length);
            CollectionAssert.AreEqual(new[] { "RowData 2020-01-01|PREV|PREV|9" }, r.Estado, "se borran los calculados y se conserva el RowData");
        }

        // Maestro importandose: se cancela justo despues del lote 2 de 3 (ya en la insercion, dentro de la transaccion;
        // gancho IS_Articulo.TrasLote, sin depender del tiempo) y se deshace todo.
        [TestMethod, TestCategory("BD")]
        public void Maestro_CancelacionDuranteLaInsercion_EstadoAnteriorIntacto()
        {
            int p = AyudaImport.CrearProyecto();
            var s = IS_Articulo.Para(p);
            try
            {
                AyudaImport.CrearArticulo(p, "PREV1");
                AyudaImport.CrearRowData(p, "PREV", "PREV", 9);
                AyudaImport.CrearCalculados(p);
                var antes = AyudaImport.Estado(p);

                var hoja = new System.Data.DataTable("Hoja1");
                foreach (object c in Cab) hoja.Columns.Add((string)c, typeof(object));
                for (int i = 0; i < 15000; i++) hoja.Rows.Add("K" + i, "desc " + i, 1);
                var libro = new System.Data.DataSet();
                libro.Tables.Add(hoja);

                using (var enLote2 = new ManualResetEventSlim(false))
                {
                    s.TrasLote = (lote, token) =>
                    {
                        if (lote != 2) return;
                        enLote2.Set();
                        token.WaitHandle.WaitOne(30000); // espera a que la prueba cancele
                    };
                    string id = s.StartImport(libro);
                    Assert.IsNotNull(id);
                    Assert.IsTrue(enLote2.Wait(60000), "la importacion no llega al lote 2: " + s.GetImportStatus(id).Status);
                    Assert.IsTrue(s.EnCurso);
                    s.DetenerEjecucion(id);

                    Assert.AreEqual("Cancelado", s.GetImportStatus(id).Status);
                }
                Assert.IsFalse(s.EnCurso);
                Assert.IsFalse(ProyectoOcupado.Hay(p));
                CollectionAssert.AreEqual(new[] { Previo }, AyudaImport.Articulos(p), "la cancelacion deja el maestro anterior");
                CollectionAssert.AreEqual(antes, AyudaImport.Estado(p), "la cancelacion deja RowData y calculados");
            }
            finally { s.TrasLote = null; AyudaImport.EliminarProyecto(p); }
        }

        // ================= ROWDATA (CSV) =================
        // Importacion en C# en dos pasadas (RowDataCsv): validacion completa sin tocar la BD y, sin errores, una
        // transaccion que borra calculados y RowData del proyecto e inserta todo. Errores con numero de linea.

        [TestMethod, TestCategory("BD")]
        public void RowData_Correcto_CRLF_YUltimaLineaSinSalto()
        {
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1;3", "01/01/2023;100;A2;1", "02/01/2023;101;A1;2")),
                "2023-01-01|100|A1|3", "2023-01-01|100|A2|1", "2023-01-02|101|A1|2");
            RowDataCompletado(RowData(CabCsv + "\r\n01/01/2023;100;A1;3\r\n01/01/2023;101;A2;4"),
                "2023-01-01|100|A1|3", "2023-01-01|101|A2|4");
        }

        // Antes: con LF informaba "Completado" con N lineas pero no importaba ninguna.
        [TestMethod, TestCategory("BD")]
        public void RowData_SoloLF_OSoloCR_ImportaLasFilas()
        {
            foreach (string nl in new[] { "\n", "\r" })
                RowDataCompletado(RowData(CabCsv + nl + "01/01/2023;100;A1;3" + nl + "01/01/2023;100;A2;1" + nl + "02/01/2023;101;A1;2" + nl),
                    "2023-01-01|100|A1|3", "2023-01-01|100|A2|1", "2023-01-02|101|A1|2");
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_LaPrimeraLineaSiempreSeDescarta()
        {
            RowDataCompletado(RowData("x;y;z;w\r\n01/01/2023;100;A1;3\r\n"), "2023-01-01|100|A1|3");
            // Sin cabecera se pierde la primera fila de datos.
            RowDataCompletado(RowData("01/01/2023;100;A1;3\r\n01/01/2023;100;A2;1\r\n"), "2023-01-01|100|A2|1");
            // Con BOM UTF-8 igual.
            RowDataCompletado(RowData("01/01/2023;100;A1;3\r\n01/01/2023;101;A2;4\r\n", AyudaImport.Utf8ConBom), "2023-01-01|101|A2|4");
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1;3"), AyudaImport.Utf8ConBom), "2023-01-01|100|A1|3");
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_CantidadNegativa_SeAceptaYRestaVentas()
        {
            var r = RowData(Csv("01/01/2023;100;A1;-3"), procesar: true);
            RowDataCompletado(r, "2023-01-01|100|A1|-3");
            CollectionAssert.AreEqual(new[] { "100|2023-01-01|A1|-3" }, r.Pedidos);
            CollectionAssert.AreEqual(new[] { "A1|-3|1", "A2|0|0" }, r.Ventas);
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_PedidoOCodigoVacios_ErrorConLineaYDatosIntactos()
        {
            ErrorYDatosIntactos(RowData(Csv("01/01/2023;;A1;3")), ErrorLineas("Línea 2: el número de pedido está vacío"));
            ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;3", "01/01/2023;100;  ;3")), ErrorLineas("Línea 3: el código de producto está vacío"));
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_CantidadNoEntera_Error()
        {
            ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;")), ErrorLineas("Línea 2: la cantidad «» no es un número entero"));
            foreach (string c in new[] { "1,5", "1.5", "1.000", "abc" })
                ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;" + c)), ErrorLineas("Línea 2: la cantidad «" + c + "» no es un número entero"));
            // Espacios alrededor del numero: se aceptan.
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1; 3 ")), "2023-01-01|100|A1|3");
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_Fechas()
        {
            RowDataCompletado(RowData(Csv("1/1/2023;100;A1;3")), "2023-01-01|100|A1|3");
            RowDataCompletado(RowData(Csv("31/12/2023;100;A1;3")), "2023-12-31|100|A1|3");
            foreach (string f in new[] { "2023-01-01", "01/01/23", "01/13/2023", "31/02/2023", "01-01-2023", "01.01.2023", "01/01/2023 10:30", "" })
                ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;3", f + ";100;A1;3")), ErrorLineas("Línea 3: la fecha «" + f + "» no tiene el formato dd/mm/aaaa"));
        }

        // Antes: pedido y codigo de mas de 10 caracteres fallaban (varchar(10)); ahora hasta 50 (como el maestro).
        [TestMethod, TestCategory("BD")]
        public void RowData_PedidoYCodigoHasta50Caracteres_YCruzanConElMaestro()
        {
            string p50 = new string('P', 50), c11 = "ABCDEFGHIJK", c50 = new string('Z', 50);
            var r = RowData(Csv("01/01/2023;" + p50 + ";" + c11 + ";3", "01/01/2023;12345678901;" + c50 + ";2"), maestro: new[] { c11, c50 }, procesar: true);
            RowDataCompletado(r, "2023-01-01|" + p50 + "|" + c11 + "|3", "2023-01-01|12345678901|" + c50 + "|2");
            CollectionAssert.AreEqual(new[] { "12345678901|2023-01-01|" + c50 + "|2", p50 + "|2023-01-01|" + c11 + "|3" }, r.Pedidos);
            CollectionAssert.AreEqual(new[] { c11 + "|3|1", c50 + "|2|1" }, r.Ventas);

            ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;3", "01/01/2023;" + new string('P', 51) + ";A1;3")),
                ErrorLineas("Línea 3: el número de pedido supera los 50 caracteres"));
            ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;" + new string('Z', 51) + ";3")),
                ErrorLineas("Línea 2: el código de producto supera los 50 caracteres"));
        }

        // Antes: se importaba por lotes de 10.000 lineas y un error dejaba una importacion parcial. Ahora es todo o
        // nada: un error en cualquier linea (al principio, en la 15.000 o al final) deja RowData y calculados intactos.
        [TestMethod, TestCategory("BD")]
        public void RowData_ErrorEnCualquierLineaDeUnFicheroGrande_TodoONada()
        {
            foreach (int malo in new[] { 2, 15000, 20001 })
            {
                var sb = new StringBuilder(CabCsv + "\r\n");
                for (int linea = 2; linea <= 20001; linea++)
                    sb.Append(linea == malo ? "01/01/2023;MALO;A1;x\r\n" : "01/01/2023;" + linea + ";A1;1\r\n");
                ErrorYDatosIntactos(RowData(sb.ToString()), ErrorLineas("Línea " + malo + ": la cantidad «x» no es un número entero"));
            }
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_MasDeDiezErrores_DiezConSuLineaYElResto()
        {
            var sb = new StringBuilder(CabCsv + "\r\n");
            for (int linea = 2; linea <= 31; linea++) sb.Append(linea % 2 == 0 ? "01/01/2023;100;A1;1\r\n" : "01/01/2023;100;;1\r\n");
            var r = RowData(sb.ToString());
            var diez = Enumerable.Range(0, 10).Select(i => "Línea " + (3 + 2 * i) + ": el código de producto está vacío");
            ErrorYDatosIntactos(r, ErrorLineas(string.Join("; ", diez) + " (y 5 más)"));
        }

        // Fichero importandose: se cancela justo despues del lote 2 de 3 (ya en la insercion, dentro de la transaccion;
        // gancho IS_RowData.TrasLote, sin depender del tiempo) y se deshace todo.
        [TestMethod, TestCategory("BD")]
        public void RowData_CancelacionDuranteLaInsercion_EstadoAnteriorIntacto()
        {
            int p = AyudaImport.CrearProyecto();
            var s = IS_RowData.Para(p);
            string csv = null;
            try
            {
                PrepararDatosPrevios(p);
                ConVentasYUbicaciones(p);
                var antes = AyudaImport.Estado(p);
                var sb = new StringBuilder(CabCsv + "\r\n");
                for (int i = 0; i < 15000; i++) sb.Append("01/01/2023;").Append(i).Append(";A1;1\r\n");
                csv = AyudaImport.EscribirCsv(p, AyudaImport.Utf8SinBom.GetBytes(sb.ToString()));

                using (var enLote2 = new ManualResetEventSlim(false))
                {
                    s.TrasLote = (lote, token) =>
                    {
                        if (lote != 2) return;
                        enLote2.Set();
                        token.WaitHandle.WaitOne(30000); // espera a que la prueba cancele
                    };
                    string id = s.StartImport(csv);
                    Assert.IsNotNull(id);
                    Assert.IsTrue(enLote2.Wait(60000), "la importacion no llega al lote 2: " + s.GetImportStatus(id).Status);
                    Assert.IsTrue(s.EnCurso);
                    s.DetenerEjecucion(id);

                    Assert.AreEqual("Cancelado", s.GetImportStatus(id).Status);
                }
                Assert.IsFalse(s.EnCurso);
                Assert.IsFalse(ProyectoOcupado.Hay(p));
                Assert.IsFalse(File.Exists(csv), "el CSV debe borrarse al cancelar");
                CollectionAssert.AreEqual(antes, AyudaImport.Estado(p), "la cancelacion deshace todo");
                CollectionAssert.AreEqual(VentasPrevias, VentasYUbicacion(p), "la cancelacion no reinicia ventas ni ubicaciones");
            }
            finally
            {
                s.TrasLote = null;
                AyudaImport.EliminarProyecto(p);
                if (csv != null) ArchivosImportacion.Eliminar(csv);
            }
        }

        // ---------- Estado calculado coherente tras importar RowData ----------

        private static readonly string[] VentasPrevias = { "A1|5|3|7", "A2|4|2|9" };

        // Articulos A1 y A2 con ventas, ordenes y ubicacion de un calculo anterior (VentasPrevias).
        private static void ConVentasYUbicaciones(int p)
        {
            AyudaImport.Ejecutar("UPDATE dbo.Articulo SET ventas = 5, ordenes = 3, ubicacion = 7 WHERE idProyecto = @p0 AND codigo = 'A1'; " +
                                 "UPDATE dbo.Articulo SET ventas = 4, ordenes = 2, ubicacion = 9 WHERE idProyecto = @p0 AND codigo = 'A2';", p);
            CollectionAssert.AreEqual(VentasPrevias, VentasYUbicacion(p));
        }

        private static List<string> VentasYUbicacion(int p)
        {
            return AyudaImport.Filas("SELECT codigo, ventas, ordenes, ubicacion FROM dbo.Articulo WHERE idProyecto = @p0 ORDER BY id", p);
        }

        private static int NivelMenu(int p)
        {
            using (var db = new DPI.DAL.Repositorios.UnidadTrabajoDPI(p)) return DPI.Servicios.MenuProyecto.Calcular(db);
        }

        // Antes: tras reimportar el RowData las ventas, ordenes y ubicaciones anteriores seguian en el maestro y, al
        // Actualizar, el menu volvia al nivel 3 con ubicaciones de otros datos. Ahora se reinician en la transaccion.
        [TestMethod, TestCategory("BD")]
        public void RowData_ImportacionCorrecta_ReiniciaVentasOrdenesYUbicaciones()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                PrepararDatosPrevios(p);
                ConVentasYUbicaciones(p);
                Assert.AreEqual(3, NivelMenu(p), "con calculados y ubicaciones");

                var r = AyudaImport.ImportarCsv(p, Csv("01/01/2023;100;A1;3"));
                RowDataCompletado(r, "2023-01-01|100|A1|3");
                CollectionAssert.AreEqual(new[] { "A1|0|0|0", "A2|0|0|0" }, VentasYUbicacion(p));
                Assert.AreEqual(1, NivelMenu(p), "sin calculados");
                // Al volver a calcular (Actualizar) el nivel es 2, no 3: no quedan ubicaciones antiguas.
                AyudaImport.CrearCalculados(p);
                Assert.AreEqual(2, NivelMenu(p));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_ImportacionFallida_NoCambiaVentasNiUbicaciones()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                PrepararDatosPrevios(p);
                ConVentasYUbicaciones(p);
                var antes = AyudaImport.Estado(p);
                var r = AyudaImport.ImportarCsv(p, Csv("01/01/2023;100;A1;x"));
                StringAssert.StartsWith(r.Status, "Error: ");
                CollectionAssert.AreEqual(antes, r.Estado);
                CollectionAssert.AreEqual(VentasPrevias, VentasYUbicacion(p));
                Assert.AreEqual(3, NivelMenu(p));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        // Error inesperado de BD durante la insercion (simulado con el gancho TrasLote): mensaje de una linea con el
        // prefijo comun y todo intacto (RowData, calculados, ventas y ubicaciones).
        [TestMethod, TestCategory("BD")]
        public void RowData_ErrorInesperadoDuranteLaInsercion_MensajeComunYTodoIntacto()
        {
            int p = AyudaImport.CrearProyecto();
            var s = IS_RowData.Para(p);
            try
            {
                PrepararDatosPrevios(p);
                ConVentasYUbicaciones(p);
                var antes = AyudaImport.Estado(p);
                s.TrasLote = (lote, token) => { throw new InvalidOperationException("Fallo simulado\r\nen dos lineas " + new string('x', 300)); };
                var r = AyudaImport.ImportarCsv(p, Csv("01/01/2023;100;A1;3"));
                string detalle = ("Fallo simulado en dos lineas " + new string('x', 300)).Substring(0, 200) + "…";
                Assert.AreEqual("Error: Se ha producido un error durante la importación. " + detalle, r.Status);
                Assert.AreEqual(0, r.TotalLineas);
                CollectionAssert.AreEqual(antes, r.Estado);
                CollectionAssert.AreEqual(VentasPrevias, VentasYUbicacion(p));
            }
            finally { s.TrasLote = null; AyudaImport.EliminarProyecto(p); }
        }

        // El maestro ya era coherente: sustituye los articulos y los nuevos empiezan con ventas, ordenes y ubicacion 0.
        [TestMethod, TestCategory("BD")]
        public void Maestro_ImportacionCorrecta_ArticulosSinVentasNiUbicaciones()
        {
            int p = AyudaImport.CrearProyecto();
            try
            {
                PrepararDatosPrevios(p);
                ConVentasYUbicaciones(p);
                var r = AyudaImport.ImportarMaestro(p, AyudaImport.Xlsx(new[] { Cab, AyudaImport.F("A1", "a", 1), AyudaImport.F("A2", "b", 1) }));
                Assert.AreEqual("Completado", r.Status);
                CollectionAssert.AreEqual(new[] { "A1|0|0|0", "A2|0|0|0" }, VentasYUbicacion(p));
                Assert.AreEqual(1, NivelMenu(p));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_ProductoFueraDelMaestro_SeDescartaAlProcesar()
        {
            var r = RowData(Csv("01/01/2023;100;A1;3", "01/01/2023;100;ZZ;5", "01/01/2023;101;ZZ;1"), procesar: true);
            Assert.AreEqual("Completado", r.Status);
            Assert.AreEqual(3, r.Filas.Count, "RowData guarda tambien las lineas sin articulo");
            CollectionAssert.AreEqual(new[] { "100|2023-01-01|A1|3" }, r.Pedidos);
            CollectionAssert.AreEqual(new[] { "A1|3|1", "A2|0|0" }, r.Ventas);
        }

        // Cruce sin mayusculas; los ceros a la izquierda cuentan. Los espacios de los extremos de pedido y codigo se
        // recortan al importar (antes " A1" no cruzaba).
        [TestMethod, TestCategory("BD")]
        public void RowData_CruceConElMaestro_MayusculasSiCerosYEspaciosRecortados()
        {
            var r = RowData(Csv("01/01/2023;100;2;3", "01/01/2023;100;0002;1", "01/01/2023;101;a1;2", "01/01/2023;102;A1 ;4", "01/01/2023;103; A1;5", "01/01/2023; 104 ;A1;6"),
                maestro: new[] { "A1", "0002" }, procesar: true);
            Assert.AreEqual("Completado", r.Status);
            CollectionAssert.AreEqual(new[] { "2023-01-01|100|2|3", "2023-01-01|100|0002|1", "2023-01-01|101|a1|2", "2023-01-01|102|A1|4", "2023-01-01|103|A1|5", "2023-01-01|104|A1|6" }, r.Filas);
            CollectionAssert.AreEqual(new[] { "100|2023-01-01|0002|1", "101|2023-01-01|A1|2", "102|2023-01-01|A1|4", "103|2023-01-01|A1|5", "104|2023-01-01|A1|6" }, r.Pedidos);
            CollectionAssert.AreEqual(new[] { "A1|17|4", "0002|1|1" }, r.Ventas);
        }

        // Antes: las tildes y la Ñ se leian alteradas en todas las codificaciones y no cruzaban con el maestro.
        [TestMethod, TestCategory("BD")]
        public void RowData_CodigosConTildeOEnie_CruzanEnTodasLasCodificaciones()
        {
            var casos = new[]
            {
                Tuple.Create(AyudaImport.Ansi, false), Tuple.Create(AyudaImport.Utf8SinBom, false), Tuple.Create(AyudaImport.Utf8ConBom, false),
                Tuple.Create(Encoding.Unicode, true)
            };
            foreach (var c in casos)
            {
                string nombre = c.Item1.EncodingName + (c.Item2 || c.Item1 == AyudaImport.Utf8ConBom ? " con BOM" : "");
                var r = RowData(Csv("01/01/2023;100;CAFÉ;3", "01/01/2023;101;PEÑA;1"), c.Item1, new[] { "CAFÉ", "PEÑA" }, true, c.Item2);
                RowDataCompletado(r, "2023-01-01|100|CAFÉ|3", "2023-01-01|101|PEÑA|1");
                CollectionAssert.AreEqual(new[] { "100|2023-01-01|CAFÉ|3", "101|2023-01-01|PEÑA|1" }, r.Pedidos, nombre);
                CollectionAssert.AreEqual(new[] { "CAFÉ|3|1", "PEÑA|1|1" }, r.Ventas, nombre);
            }
            // Sin tilde no casa con el maestro con tilde (la comparacion distingue acentos).
            var s = RowData(Csv("01/01/2023;100;CAFE;3"), maestro: new[] { "CAFÉ" }, procesar: true);
            Assert.AreEqual(0, s.Pedidos.Count);
        }

        // Antes: una linea en blanco (o ";;;") al final daba error y borraba el RowData.
        [TestMethod, TestCategory("BD")]
        public void RowData_LineasEnBlancoYDeSoloSeparadores_SeIgnoran()
        {
            RowDataCompletado(RowData(CabCsv + "\r\n01/01/2023;100;A1;3\r\n\r\n"), "2023-01-01|100|A1|3");
            RowDataCompletado(RowData(CabCsv + "\r\n01/01/2023;100;A1;3\r\n\r\n\r\n   \r\n"), "2023-01-01|100|A1|3");
            RowDataCompletado(RowData(CabCsv + "\r\n01/01/2023;100;A1;3\r\n\r\n01/01/2023;101;A2;4\r\n"), "2023-01-01|100|A1|3", "2023-01-01|101|A2|4");
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1;3", ";;;", ";;;")), "2023-01-01|100|A1|3");
            // El numero de linea de los errores cuenta las lineas ignoradas.
            ErrorYDatosIntactos(RowData(CabCsv + "\r\n\r\n;;;\r\n01/01/2023;100;A1;x\r\n"), ErrorLineas("Línea 4: la cantidad «x» no es un número entero"));
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_Comillas_SeInterpretan()
        {
            RowDataCompletado(RowData(Csv("\"01/01/2023\";\"100\";\"A1\";\"3\"")), "2023-01-01|100|A1|3");
            RowDataCompletado(RowData(Csv("01/01/2023;\"1;0\";A1;3")), "2023-01-01|1;0|A1|3");
            RowDataCompletado(RowData(Csv("01/01/2023;100;\"A\"\"1\";3")), "2023-01-01|100|A\"1|3");
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_NumeroDeColumnasOSeparadorDistintos_Error()
        {
            ErrorYDatosIntactos(RowData(CabCsv + ";Extra\r\n01/01/2023;100;A1;3;x\r\n"), ErrorLineas("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 5"));
            // Columnas sobrantes VACIAS al final (Excel añade ';'): se toleran.
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1;3;", "01/01/2023;101;A2;4;;")), "2023-01-01|100|A1|3", "2023-01-01|101|A2|4");
            ErrorYDatosIntactos(RowData(Csv("01/01/2023;100;A1;3;;x")), ErrorLineas("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 6"));
            ErrorYDatosIntactos(RowData("Dia;Pedido;CodProd\r\n01/01/2023;100;A1\r\n01/01/2023;101;A2\r\n"),
                ErrorLineas("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 3; Línea 3: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 3"));
            ErrorYDatosIntactos(RowData("Dia,Pedido,CodProd,Unidades\r\n01/01/2023,100,A1,3\r\n"), ErrorLineas("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 1"));
            ErrorYDatosIntactos(RowData("Dia\tPedido\tCodProd\tUnidades\r\n01/01/2023\t100\tA1\t3\r\n"), ErrorLineas("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 1"));
            // UTF-16 sin BOM no se reconoce: se lee como texto con caracteres nulos y la fecha no es valida.
            var r = RowData(Csv("01/01/2023;100;A1;3"), Encoding.Unicode);
            StringAssert.StartsWith(r.Status, "Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 2: ");
            CollectionAssert.AreEqual(r.EstadoAntes, r.Estado);
        }

        // Antes: "Completado" (con 0 o -1 lineas) y el RowData anterior borrado.
        [TestMethod, TestCategory("BD")]
        public void RowData_SoloCabeceraOVacio_ErrorYDatosIntactos()
        {
            ErrorYDatosIntactos(RowData(CabCsv + "\r\n"), ErrorSinDatos);
            ErrorYDatosIntactos(RowData(CabCsv), ErrorSinDatos);
            ErrorYDatosIntactos(RowData(""), ErrorSinDatos);
            ErrorYDatosIntactos(RowData(CabCsv + "\r\n\r\n;;;\r\n"), ErrorSinDatos);
        }

        // SqlBulkCopy con CheckConstraints: la FK de RowData a Proyecto sigue siendo de confianza tras importar.
        [TestMethod, TestCategory("BD")]
        public void RowData_ImportacionCorrecta_FkRowDataProyectoSigueDeConfianza()
        {
            Func<string> confianza = () => AyudaImport.Filas("SELECT is_not_trusted FROM sys.foreign_keys WHERE name = 'FK_RowData_Proyecto'").Single();
            Assert.AreEqual("False", confianza(), "la FK debe ser de confianza antes (script 2026-12-23_ajustes_importacion.sql)");
            RowDataCompletado(RowData(Csv("01/01/2023;100;A1;3")), "2023-01-01|100|A1|3");
            Assert.AreEqual("False", confianza(), "is_not_trusted debe seguir a 0 tras la importacion");
        }

        [TestMethod, TestCategory("BD")]
        public void RowData_LineasRepetidas_SeSumanEnPedido()
        {
            var r = RowData(Csv("01/01/2023;100;A1;3", "01/01/2023;100;A1;2", "02/01/2023;100;A1;1", "01/01/2023;101;A1;4"), procesar: true);
            Assert.AreEqual("Completado", r.Status);
            Assert.AreEqual(4, r.TotalLineas);
            Assert.AreEqual(4, r.Filas.Count);
            CollectionAssert.AreEqual(new[] { "100|2023-01-01|A1|5", "100|2023-01-02|A1|1", "101|2023-01-01|A1|4" }, r.Pedidos);
            CollectionAssert.AreEqual(new[] { "A1|10|2", "A2|0|0" }, r.Ventas);
        }
    }
}
