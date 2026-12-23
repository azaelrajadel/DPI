using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using DPI.Models.Clases;
using DPI.Servicios;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Tarea 8: procesos por proyecto (gestor, limite de optimizaciones, proyecto ocupado) y ficheros de importacion.
    // Las de BD crean proyectos de prueba (nombre "__test_t8__") y los borran con sp_EliminarProyecto en finally.
    [TestClass]
    public class ProcesosTests
    {
        private const string Prefijo = "__test_t8__";
        // Carpeta de los CSV temporales de las pruebas de importacion (se borra al terminar cada prueba).
        private const string CarpetaSql = @"C:\Users\Public\dpi_test_import";

        // ---------- GestorProcesos ----------

        [TestMethod]
        public void GestorProcesos_MismaInstanciaPorProyecto_YDistintaEntreProyectos()
        {
            var g = new GestorProcesos<object>();
            Func<int, object> f = id => new object();
            Assert.IsFalse(g.Existe(1));
            var a = g.Para(1, f);
            Assert.AreSame(a, g.Para(1, f));
            Assert.AreNotSame(a, g.Para(2, f));
            Assert.IsTrue(g.Existe(1));
            Assert.AreSame(a, g.Buscar(1));
            Assert.IsNull(g.Buscar(3));
            g.Quitar(1);
            Assert.IsFalse(g.Existe(1));
            Assert.AreNotSame(a, g.Para(1, f));
        }

        [TestMethod]
        public void Servicios_ParaProyecto_UnaInstanciaPorProyecto()
        {
            Assert.AreSame(GeneticAlgorithmService.Para(-101), GeneticAlgorithmService.Para(-101));
            Assert.AreNotSame(GeneticAlgorithmService.Para(-101), GeneticAlgorithmService.Para(-102));
            Assert.AreEqual(-102, GeneticAlgorithmService.Para(-102).IdProyecto);
            Assert.AreSame(IS_Articulo.Para(-101), IS_Articulo.Para(-101));
            Assert.AreNotSame(IS_Articulo.Para(-101), IS_Articulo.Para(-102));
            Assert.AreEqual(-101, IS_Articulo.Para(-101).IdProyecto);
            Assert.AreSame(IS_RowData.Para(-101), IS_RowData.Para(-101));
            Assert.AreNotSame(IS_RowData.Para(-101), IS_RowData.Para(-102));
            Assert.AreEqual(-102, IS_RowData.Para(-102).IdProyecto);
            Assert.IsFalse(ProyectoOcupado.Hay(-101));
            Assert.IsFalse(ProyectoOcupado.Hay(-999));
        }

        // ---------- LimiteOptimizaciones ----------

        [TestMethod]
        public void LimiteOptimizaciones_Maximo2()
        {
            Assert.AreEqual(2, LimiteOptimizaciones.Maximo);
            try
            {
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(1));
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(2));
                Assert.IsFalse(LimiteOptimizaciones.TryReservar(3));
                LimiteOptimizaciones.Liberar(1);
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(3));
                Assert.IsFalse(LimiteOptimizaciones.TryReservar(2));
            }
            finally
            {
                LimiteOptimizaciones.Liberar(1);
                LimiteOptimizaciones.Liberar(2);
                LimiteOptimizaciones.Liberar(3);
            }
        }

        [TestMethod]
        public void LimiteOptimizaciones_ReReservarMismoProyecto_False()
        {
            try
            {
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(7));
                Assert.IsFalse(LimiteOptimizaciones.TryReservar(7));
                LimiteOptimizaciones.Liberar(7);
                LimiteOptimizaciones.Liberar(7); // liberar dos veces no descuadra
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(7));
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(8));
                Assert.IsFalse(LimiteOptimizaciones.TryReservar(9));
            }
            finally
            {
                LimiteOptimizaciones.Liberar(7);
                LimiteOptimizaciones.Liberar(8);
                LimiteOptimizaciones.Liberar(9);
            }
        }

        // ---------- ArchivosImportacion (foco 2) ----------

        private static string CarpetaTemporal()
        {
            string c = Path.Combine(Path.GetTempPath(), "dpi_t8_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(c);
            return c;
        }

        [TestMethod]
        public void RutaTemporal_MismoNombreEnDosProyectos_RutasDistintas()
        {
            string c = CarpetaTemporal();
            try
            {
                string r1 = ArchivosImportacion.RutaTemporal(c, 1, "x.csv");
                string r2 = ArchivosImportacion.RutaTemporal(c, 2, "x.csv");
                Assert.AreNotEqual(r1, r2);
                Assert.AreNotEqual(r1, ArchivosImportacion.RutaTemporal(c, 1, "x.csv"));
                Assert.IsTrue(Path.GetFileName(r1).StartsWith("1_"));
                Assert.IsTrue(Path.GetFileName(r2).StartsWith("2_"));
                Assert.IsTrue(r1.EndsWith("_x.csv"));
                Assert.AreEqual(Path.GetFullPath(c), Path.GetDirectoryName(r1));
            }
            finally { Directory.Delete(c, true); }
        }

        [TestMethod]
        public void RutaTemporal_NombreMalicioso_QuedaDentroDeLaCarpeta()
        {
            string c = CarpetaTemporal();
            try
            {
                string carpeta = Path.GetFullPath(c);
                foreach (string malo in new[] { @"..\..\evil.csv", "../../evil.csv", @"C:\Windows\evil.csv", "..", "...", "", null, "a<b>|c\"d.csv", @"\\servidor\x\evil.csv", "C:evil.csv" })
                {
                    string r = ArchivosImportacion.RutaTemporal(c, 5, malo);
                    Assert.AreEqual(carpeta, Path.GetDirectoryName(Path.GetFullPath(r)), "nombre: " + malo);
                    string nombre = Path.GetFileName(r);
                    Assert.IsTrue(nombre.StartsWith("5_"), "nombre: " + malo);
                    Assert.IsFalse(nombre.Contains(".."), "nombre: " + malo);
                    Assert.IsFalse(nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0, "nombre: " + malo);
                }
                Assert.IsTrue(ArchivosImportacion.RutaTemporal(c, 5, @"..\..\evil.csv").EndsWith("_evil.csv"));
            }
            finally { Directory.Delete(c, true); }
        }

        [TestMethod]
        public void Usar_ElFinallyEliminaElFicheroAunqueLaImportacionLance()
        {
            string c = CarpetaTemporal();
            try
            {
                string r = ArchivosImportacion.RutaTemporal(c, 1, "x.csv");
                try
                {
                    ArchivosImportacion.Usar(r, ruta =>
                    {
                        File.WriteAllText(ruta, "contenido");
                        Assert.IsTrue(File.Exists(ruta));
                        throw new InvalidOperationException("fallo simulado");
                    });
                    Assert.Fail("se esperaba la excepcion de la importacion");
                }
                catch (InvalidOperationException e)
                {
                    Assert.AreEqual("fallo simulado", e.Message);
                }
                Assert.IsFalse(File.Exists(r));
                Assert.AreEqual(0, Directory.GetFiles(c).Length);
            }
            finally { Directory.Delete(c, true); }
        }

        [TestMethod]
        public void Eliminar_FicheroInexistente_NoLanza()
        {
            ArchivosImportacion.Eliminar(Path.Combine(Path.GetTempPath(), "no_existe_" + Guid.NewGuid().ToString("N") + ".csv"));
            ArchivosImportacion.Eliminar(null);
            ArchivosImportacion.Eliminar("");
        }

        // Huerfanos de importaciones interrumpidas (reciclado del pool): solo los del patron y con mas de la antiguedad.
        [TestMethod]
        public void LimpiarHuerfanos_BorraSoloLosDelPatronYViejos()
        {
            string c = CarpetaTemporal();
            try
            {
                string viejo = Path.Combine(c, "12_" + Guid.NewGuid().ToString("N") + "_Rowdata.csv");
                string reciente = Path.Combine(c, "12_" + Guid.NewGuid().ToString("N") + "_Rowdata.csv");
                string otroViejo = Path.Combine(c, "Ubicaciones.xlsx");
                string casiPatron = Path.Combine(c, "12_" + Guid.NewGuid().ToString("N").ToUpperInvariant() + "_x.csv");
                foreach (string f in new[] { viejo, reciente, otroViejo, casiPatron }) File.WriteAllText(f, "x");
                DateTime hace2h = DateTime.UtcNow.AddHours(-2);
                File.SetLastWriteTimeUtc(viejo, hace2h);
                File.SetCreationTimeUtc(viejo, hace2h);
                File.SetLastWriteTimeUtc(otroViejo, hace2h);
                File.SetLastWriteTimeUtc(casiPatron, hace2h);

                ArchivosImportacion.LimpiarHuerfanos(c, TimeSpan.FromHours(1));

                Assert.IsFalse(File.Exists(viejo), "casa y es viejo: se borra");
                Assert.IsTrue(File.Exists(reciente), "casa pero es reciente: se conserva");
                Assert.IsTrue(File.Exists(otroViejo), "no casa: se conserva");
                Assert.IsTrue(File.Exists(casiPatron), "guid en mayusculas no casa: se conserva");
            }
            finally { Directory.Delete(c, true); }
        }

        [TestMethod]
        public void LimpiarHuerfanos_CarpetaInexistenteONula_NoLanza()
        {
            ArchivosImportacion.LimpiarHuerfanos(Path.Combine(Path.GetTempPath(), "no_existe_" + Guid.NewGuid().ToString("N")), TimeSpan.FromHours(1));
            ArchivosImportacion.LimpiarHuerfanos(null, TimeSpan.FromHours(1));
        }

        // ---------- BD: utilidades ----------

        private static int CrearProyecto()
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = Prefijo, cliente = "test", fecha = DateTime.Now, idUsuario = "u-test-t8" };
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

        private static int CrearArticulo(int idProyecto, string codigo)
        {
            using (var ctx = new DPIEntities())
            {
                var a = new Articulo { idProyecto = idProyecto, codigo = codigo, descripcion = "previo", peso = 1, ventas = 1, ordenes = 1, ubicacion = 0 };
                ctx.Articulo.Add(a);
                ctx.SaveChanges();
                return a.id;
            }
        }

        // Datos calculados y RowData de un proyecto (los que la reimportacion debe borrar o conservar).
        private static void CrearCalculados(int idProyecto, int idA, int idB)
        {
            using (var ctx = new DPIEntities())
            {
                ctx.Database.ExecuteSqlCommand(
                    "INSERT INTO Pedido (fecha, idArticulo, cantidad, codigo, idProyecto) VALUES (GETDATE(), @p1, 1, 'P1', @p0);" +
                    "INSERT INTO CalcIncidenciaConjunta (idArticuloA, idArticuloB, cantidad, idProyecto) VALUES (@p1, @p2, 1, @p0);" +
                    "INSERT INTO IndicadoresRelMixtas (idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia, idProyecto) VALUES (@p1, 'a', @p2, 'b', 1, 1, @p0);" +
                    "INSERT INTO IndicadoresTop20 (id, descripcion, ventas, idProyecto) VALUES (@p1, 'a', 1, @p0);" +
                    "INSERT INTO RowData (pedido, codProd, fecha, cantidad, idProyecto) VALUES ('P1', 'A1', GETDATE(), 1, @p0);",
                    idProyecto, idA, idB);
            }
        }

        private static int Contar(string tabla, int idProyecto)
        {
            using (var ctx = new DPIEntities())
                return ctx.Database.SqlQuery<int>("SELECT COUNT(*) FROM dbo." + tabla + " WHERE idProyecto = @p0", idProyecto).Single();
        }

        private static DataSet Maestro(params string[] codigos)
        {
            var t = new DataTable("Hoja1");
            t.Columns.Add("CodProd", typeof(string));
            t.Columns.Add("Descripcion", typeof(string));
            t.Columns.Add("Peso", typeof(double));
            foreach (string c in codigos) t.Rows.Add(c, "nuevo " + c, 2.5);
            var ds = new DataSet();
            ds.Tables.Add(t);
            return ds;
        }

        private static string[] CodigosDe(int idProyecto)
        {
            using (var ctx = new DPIEntities())
                return ctx.Articulo.AsNoTracking().Where(a => a.idProyecto == idProyecto).Select(a => a.codigo).OrderBy(x => x).ToArray();
        }

        // ---------- BD: importacion de maestro (foco 4) ----------

        [TestMethod]
        [TestCategory("BD")]
        public void ImportarMaestro_CodigoDuplicado_ErrorLegibleYMaestroAnteriorIntacto()
        {
            int p = CrearProyecto();
            try
            {
                int a = CrearArticulo(p, "A1");
                int b = CrearArticulo(p, "A2");
                CrearCalculados(p, a, b);
                try
                {
                    IS_Articulo.Para(p).ImportarDatos(Maestro("X1", "X2", "X1"), CancellationToken.None);
                    Assert.Fail("se esperaba error por codigo duplicado");
                }
                catch (InvalidOperationException e)
                {
                    StringAssert.Contains(e.Message, "duplicado");
                    StringAssert.Contains(e.Message, "X1");
                    Assert.IsFalse(e.Message.Contains("UX_Articulo"), "mensaje no legible: " + e.Message);
                }
                CollectionAssert.AreEqual(new[] { "A1", "A2" }, CodigosDe(p));
                // La transaccion completa se deshace: tampoco se han borrado los calculados.
                Assert.AreEqual(1, Contar("Pedido", p));
                Assert.AreEqual(1, Contar("CalcIncidenciaConjunta", p));
                Assert.AreEqual(1, Contar("IndicadoresRelMixtas", p));
                Assert.AreEqual(1, Contar("IndicadoresTop20", p));
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void ImportarMaestro_Correcto_ReemplazaSoloElProyecto_BorraCalculadosYConservaRowData()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int a = CrearArticulo(p1, "A1");
                int b = CrearArticulo(p1, "A2");
                CrearCalculados(p1, a, b);
                int c = CrearArticulo(p2, "A1");
                int d = CrearArticulo(p2, "B2");
                CrearCalculados(p2, c, d);

                int n = IS_Articulo.Para(p1).ImportarDatos(Maestro("N1", "N2", "N3"), CancellationToken.None);

                Assert.AreEqual(3, n);
                CollectionAssert.AreEqual(new[] { "N1", "N2", "N3" }, CodigosDe(p1));
                Assert.AreEqual(0, Contar("Pedido", p1));
                Assert.AreEqual(0, Contar("CalcIncidenciaConjunta", p1));
                Assert.AreEqual(0, Contar("IndicadoresRelMixtas", p1));
                Assert.AreEqual(0, Contar("IndicadoresTop20", p1));
                Assert.AreEqual(1, Contar("RowData", p1));
                // El otro proyecto (mismo codigo A1) no se toca.
                CollectionAssert.AreEqual(new[] { "A1", "B2" }, CodigosDe(p2));
                foreach (var t in new[] { "Pedido", "CalcIncidenciaConjunta", "IndicadoresRelMixtas", "IndicadoresTop20", "RowData" })
                    Assert.AreEqual(1, Contar(t, p2), t);
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); }
        }

        // ---------- BD: importacion de RowData (lectura del CSV en C# y SqlBulkCopy en una transaccion) ----------

        private static void EsperarFin(ImportService s)
        {
            var reloj = Stopwatch.StartNew();
            while (s.EnCurso)
            {
                if (reloj.Elapsed > TimeSpan.FromSeconds(90)) Assert.Fail("la importacion no termina");
                Thread.Sleep(100);
            }
        }

        private static string EscribirCsv(int idProyecto, string nombre, string contenido)
        {
            Directory.CreateDirectory(CarpetaSql);
            string csv = ArchivosImportacion.RutaTemporal(CarpetaSql, idProyecto, nombre);
            File.WriteAllText(csv, contenido);
            return csv;
        }

        [TestMethod]
        [TestCategory("BD")]
        public void ImportarRowData_Correcto_ReemplazaRowData_BorraCalculadosYEliminaElCsv()
        {
            int p1 = CrearProyecto(), p2 = CrearProyecto();
            try
            {
                int a = CrearArticulo(p1, "A1");
                int b = CrearArticulo(p1, "A2");
                CrearCalculados(p1, a, b);
                int c = CrearArticulo(p2, "A1");
                int d = CrearArticulo(p2, "A2");
                CrearCalculados(p2, c, d);

                string csv = EscribirCsv(p1, "Rowdata.csv", "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;A1;3\r\n01/01/2023;100;A2;1\r\n02/01/2023;101;A1;2\r\n");

                var s = IS_RowData.Para(p1);
                string id = s.StartImport(csv);
                Assert.IsNotNull(id);
                EsperarFin(s);

                Assert.AreEqual("Completado", s.GetImportStatus(id).Status);
                Assert.AreEqual(100, s.GetImportStatus(id).Progress);
                Assert.AreEqual(3, s.GetImportStatus(id).TotalLineas);
                Assert.IsFalse(File.Exists(csv), "el CSV debe borrarse al terminar");
                Assert.AreEqual(3, Contar("RowData", p1));
                foreach (var t in new[] { "Pedido", "CalcIncidenciaConjunta", "IndicadoresRelMixtas", "IndicadoresTop20" })
                    Assert.AreEqual(0, Contar(t, p1), t);
                CollectionAssert.AreEqual(new[] { "A1", "A2" }, CodigosDe(p1));
                foreach (var t in new[] { "Pedido", "CalcIncidenciaConjunta", "IndicadoresRelMixtas", "IndicadoresTop20", "RowData" })
                    Assert.AreEqual(1, Contar(t, p2), t);
            }
            finally { EliminarProyecto(p1); EliminarProyecto(p2); LimpiarCarpetaSql(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void ImportarRowData_ConError_NoTocaNada_EliminaElCsvYQuedaLibre()
        {
            int p = CrearProyecto();
            try
            {
                int a = CrearArticulo(p, "A1");
                int b = CrearArticulo(p, "A2");
                CrearCalculados(p, a, b);
                string csv = EscribirCsv(p, "malo.csv", "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;A1;3\r\n2023-01-01;100;A1;3\r\n");

                var s = IS_RowData.Para(p);
                string id = s.StartImport(csv);
                Assert.IsNotNull(id);
                EsperarFin(s);

                Assert.AreEqual("Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. " +
                                "Línea 3: la fecha «2023-01-01» no tiene el formato dd/mm/aaaa.", s.GetImportStatus(id).Status);
                Assert.IsFalse(File.Exists(csv), "el CSV debe borrarse aunque la importacion falle");
                Assert.IsFalse(ProyectoOcupado.Hay(p));
                foreach (var t in new[] { "Pedido", "CalcIncidenciaConjunta", "IndicadoresRelMixtas", "IndicadoresTop20", "RowData" })
                    Assert.AreEqual(1, Contar(t, p), t);
            }
            finally { EliminarProyecto(p); LimpiarCarpetaSql(); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void ImportarRowData_EnCurso_ProyectoOcupado()
        {
            int p = CrearProyecto();
            try
            {
                string csv = EscribirCsv(p, "Rowdata.csv", "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;100;A1;3\r\n");
                var s = IS_RowData.Para(p);
                string id;
                // Bloqueo controlado: la prueba retiene una fila de RowData del proyecto en una transaccion abierta,
                // asi el proceso se queda esperando al borrar el RowData y "en curso" no depende de la velocidad.
                using (var bloqueo = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
                {
                    bloqueo.Open();
                    using (var tx = bloqueo.BeginTransaction())
                    {
                        using (var cmd = new SqlCommand("INSERT INTO dbo.RowData (pedido, codProd, fecha, cantidad, idProyecto) VALUES ('B', 'B', '20200101', 1, @p)", bloqueo, tx))
                        {
                            cmd.Parameters.AddWithValue("@p", p);
                            cmd.ExecuteNonQuery();
                        }
                        id = s.StartImport(csv);
                        Assert.IsNotNull(id);
                        Thread.Sleep(300);
                        Assert.IsTrue(s.EnCurso, "el proceso debe seguir bloqueado");
                        Assert.IsTrue(ProyectoOcupado.Hay(p), "con la importacion en marcha el proyecto esta ocupado");
                        // Segundo intento con OTRO fichero: no arranca y ese fichero se borra; el de la importacion en curso sigue.
                        string otro = EscribirCsv(p, "otro.csv", "Dia pedido;Pedido;CodProd;Unidades\r\n01/01/2023;200;A2;1\r\n");
                        Assert.IsNull(s.StartImport(otro), "no se puede iniciar otra importacion del mismo proyecto");
                        Assert.IsFalse(File.Exists(otro), "el fichero de un intento que no arranca se borra");
                        Assert.IsTrue(File.Exists(csv), "el fichero de la importacion en curso no se toca");
                        tx.Rollback();
                    }
                }
                EsperarFin(s);

                Assert.AreEqual("Completado", s.GetImportStatus(id).Status);
                Assert.AreEqual(1, Contar("RowData", p));
                Assert.IsFalse(File.Exists(csv));
                Assert.IsFalse(ProyectoOcupado.Hay(p));
            }
            finally { EliminarProyecto(p); LimpiarCarpetaSql(); }
        }

        // ---------- RowDataController.Importar: extension y mensajes del servidor ----------

        private static RowDataController ControladorRowData(int idProyecto)
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-t8";
            s["idProyecto"] = idProyecto;
            var c = new RowDataController();
            c.ControllerContext = new ControllerContext(new HttpContextFalso(s), new RouteData(), c);
            return c;
        }

        [TestMethod]
        [TestCategory("BD")]
        public void RowDataController_Importar_CsvSinDistinguirMayusculas_YMensajesDelServidor()
        {
            int p = CrearProyecto();
            try
            {
                var c = ControladorRowData(p);
                Assert.AreEqual("No se seleccionó ningún archivo.", Propiedad(c.Importar(null), "message"));
                foreach (string nombre in new[] { "datos.txt", "datos.csv.xlsx", "datos" })
                {
                    var r = c.Importar(new ArchivoFalso(nombre, "x"));
                    Assert.AreEqual(false, Propiedad(r, "success"), nombre);
                    Assert.AreEqual("Formato de archivo no soportado.", Propiedad(r, "message"), nombre);
                }
                Assert.IsFalse(Directory.Exists(CarpetaSql) && Directory.GetFiles(CarpetaSql).Length > 0, "no se guarda nada");

                // El temporal va a ~/App_Data/Importaciones (no servida como estatica); la carpeta se crea si no existe.
                LimpiarCarpetaSql();
                ServidorFalso.Pedidas.Clear();
                var ok = c.Importar(new ArchivoFalso("DATOS.CSV", "Dia pedido;Pedido;CodProd;Unidades\n01/01/2023;100;A1;3\n"));
                Assert.AreEqual(true, Propiedad(ok, "success"));
                CollectionAssert.AreEqual(new[] { "~/App_Data/Importaciones" }, ServidorFalso.Pedidas);
                Assert.IsTrue(Directory.Exists(CarpetaSql), "la carpeta de temporales se crea");
                string id = (string)Propiedad(ok, "importId");
                EsperarFin(IS_RowData.Para(p));
                Assert.AreEqual("Completado", IS_RowData.Para(p).GetImportStatus(id).Status);
                Assert.AreEqual(1, Contar("RowData", p));
                Assert.AreEqual(0, Directory.GetFiles(CarpetaSql).Length, "el temporal se borra al terminar");
            }
            finally { EliminarProyecto(p); IS_RowData.Quitar(p); LimpiarCarpetaSql(); }
        }

        // ---------- ArticuloController.GetImportStatus (fix round 1) ----------

        private static ArticuloController ControladorArticulo(int idProyecto)
        {
            var s = new SesionFalsa();
            s["idUsuario"] = "u-test-t8";
            s["idProyecto"] = idProyecto;
            var c = new ArticuloController();
            c.ControllerContext = new ControllerContext(new HttpContextFalso(s), new RouteData(), c);
            return c;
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

        [TestMethod]
        [TestCategory("BD")]
        public void GetImportStatus_Articulo_Error_DevuelveSuccessFalseConElMensaje()
        {
            int p = CrearProyecto();
            try
            {
                CrearArticulo(p, "A1");
                var s = IS_Articulo.Para(p);
                string id = s.StartImport(Maestro("X1", "X1"));
                Assert.IsNotNull(id);
                EsperarFin(s);

                var r = ControladorArticulo(p).GetImportStatus(id);
                Assert.AreEqual(false, Propiedad(r, "success"));
                string mensaje = (string)Propiedad(r, "message");
                StringAssert.StartsWith(mensaje, "Error");
                StringAssert.Contains(mensaje, "duplicados: X1");
                Assert.AreEqual(s.GetImportStatus(id).Status, mensaje);
                CollectionAssert.AreEqual(new[] { "A1" }, CodigosDe(p));
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        public void GetImportStatus_Articulo_SinProceso_RespuestaControlada()
        {
            var r = ControladorArticulo(900000001).GetImportStatus("id-que-no-existe");
            Assert.AreEqual(false, Propiedad(r, "success"));
            Assert.IsFalse(string.IsNullOrEmpty((string)Propiedad(r, "message")));
        }

        [TestMethod]
        [TestCategory("BD")]
        public void GetImportStatus_Articulo_Completado_IsCompletedTrue()
        {
            int p = CrearProyecto();
            try
            {
                var s = IS_Articulo.Para(p);
                string id = s.StartImport(Maestro("N1", "N2"));
                Assert.IsNotNull(id);
                EsperarFin(s);

                var r = ControladorArticulo(p).GetImportStatus(id);
                Assert.AreEqual(true, Propiedad(r, "success"));
                Assert.AreEqual(true, Propiedad(r, "isCompleted"));
                Assert.AreEqual(2, Propiedad(r, "totalArticulos"));
                // Los pesos 2,5 se redondean a 3 y se avisa.
                CollectionAssert.AreEqual(new[] { "2 artículos tenían un peso con decimales y se han redondeado al entero más próximo." },
                    (string[])Propiedad(r, "avisos"));
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void GetImportStatus_Articulo_CompletadoSinAvisos_ListaVacia()
        {
            int p = CrearProyecto();
            try
            {
                var t = new DataTable("Hoja1");
                t.Columns.Add("CodProd", typeof(string));
                t.Columns.Add("Descripcion", typeof(string));
                t.Columns.Add("Peso", typeof(double));
                t.Rows.Add("N1", "uno", 4);
                var ds = new DataSet();
                ds.Tables.Add(t);
                var s = IS_Articulo.Para(p);
                string id = s.StartImport(ds);
                Assert.IsNotNull(id);
                EsperarFin(s);

                var r = ControladorArticulo(p).GetImportStatus(id);
                Assert.AreEqual(true, Propiedad(r, "isCompleted"));
                Assert.AreEqual(0, ((string[])Propiedad(r, "avisos")).Length);
            }
            finally { EliminarProyecto(p); }
        }

        [TestMethod]
        [TestCategory("BD")]
        public void GetImportStatus_Articulo_ErrorDeValidacion_MensajeConPrefijoErrorYSinTocarElMaestro()
        {
            int p = CrearProyecto();
            try
            {
                CrearArticulo(p, "A1");
                var t = new DataTable("Datos");
                t.Columns.Add("CodProd", typeof(string));
                t.Columns.Add("Descripcion", typeof(string));
                t.Rows.Add("N1", "uno");
                var ds = new DataSet();
                ds.Tables.Add(t);
                var s = IS_Articulo.Para(p);
                string id = s.StartImport(ds);
                Assert.IsNotNull(id);
                EsperarFin(s);

                var r = ControladorArticulo(p).GetImportStatus(id);
                Assert.AreEqual(false, Propiedad(r, "success"));
                Assert.AreEqual("Error: La hoja «Datos» no tiene las columnas obligatorias CodProd, Descripcion y Peso.", Propiedad(r, "message"));
                CollectionAssert.AreEqual(new[] { "A1" }, CodigosDe(p));
            }
            finally { EliminarProyecto(p); }
        }

        // ---------- GeneticAlgorithmService y LimiteOptimizaciones (fix round 1) ----------

        private static void EsperarFin(GeneticAlgorithmService s)
        {
            var reloj = Stopwatch.StartNew();
            while (s.EnCurso)
            {
                if (reloj.Elapsed > TimeSpan.FromSeconds(30)) Assert.Fail("la optimizacion no termina");
                Thread.Sleep(50);
            }
        }

        [TestMethod]
        public void StartOptimization_ServidorLleno_DevuelveNullYNoRetienePlaza()
        {
            try
            {
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(-301));
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(-302));
                Assert.IsNull(GeneticAlgorithmService.Para(-201).StartOptimization(ParametrosPorDefecto.Crear(-201)));
                Assert.IsFalse(GeneticAlgorithmService.Para(-201).EnCurso);
                LimiteOptimizaciones.Liberar(-301);
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(-201), "la plaza no debe quedar retenida por el intento rechazado");
            }
            finally
            {
                LimiteOptimizaciones.Liberar(-201);
                LimiteOptimizaciones.Liberar(-301);
                LimiteOptimizaciones.Liberar(-302);
            }
        }

        [TestMethod]
        public void StartOptimization_QueFalla_LiberaLaPlazaAlTerminar()
        {
            // Proyecto inexistente y model null: la ejecucion falla enseguida (sin optimizacion real).
            var s = GeneticAlgorithmService.Para(-202);
            try
            {
                string id = s.StartOptimization(null);
                Assert.IsNotNull(id);
                EsperarFin(s);
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(-202), "la plaza debe liberarse tras fallar");
                LimiteOptimizaciones.Liberar(-202);
                // Y se puede volver a lanzar (no quedo nada retenido).
                Assert.IsNotNull(s.StartOptimization(null));
                EsperarFin(s);
                Assert.IsTrue(LimiteOptimizaciones.TryReservar(-202));
            }
            finally { LimiteOptimizaciones.Liberar(-202); }
        }

        // ---------- Dobles hechos a mano ----------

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
            private readonly HttpServerUtilityBase servidor = new ServidorFalso();
            public HttpContextFalso(HttpSessionStateBase s) { sesion = s; }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override HttpServerUtilityBase Server { get { return servidor; } }
        }

        // Server.MapPath de las rutas virtuales a la carpeta temporal de las pruebas.
        private class ServidorFalso : HttpServerUtilityBase
        {
            public static readonly List<string> Pedidas = new List<string>();
            public override string MapPath(string path) { Pedidas.Add(path); return CarpetaSql + "\\"; }
        }

        // Fichero subido: SaveAs escribe el contenido en la ruta indicada.
        private class ArchivoFalso : HttpPostedFileBase
        {
            private readonly string nombre;
            private readonly byte[] contenido;
            public ArchivoFalso(string nombre, string texto) { this.nombre = nombre; contenido = System.Text.Encoding.UTF8.GetBytes(texto); }
            public override string FileName { get { return nombre; } }
            public override int ContentLength { get { return contenido.Length; } }
            public override void SaveAs(string filename) { File.WriteAllBytes(filename, contenido); }
        }

        private static void LimpiarCarpetaSql()
        {
            try { if (Directory.Exists(CarpetaSql)) Directory.Delete(CarpetaSql, true); }
            catch (IOException) { }
        }
    }
}
