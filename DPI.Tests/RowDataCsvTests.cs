using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DPI.Models.Clases;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Lector/validador del CSV de RowData (sin BD): codificacion, finales de linea, comillas, lineas ignoradas,
    // validacion por fila con el numero de linea FISICO del fichero (la cabecera es la 1) y mensajes.
    [TestClass]
    public class RowDataCsvTests
    {
        private const string Cab = "Dia pedido;Pedido;CodProd;Unidades";
        private static readonly Encoding Utf8SinBom = new UTF8Encoding(false);
        private static readonly Encoding Ansi = Encoding.GetEncoding(1252);

        private static MemoryStream Flujo(string texto, Encoding enc = null, bool bom = false)
        {
            enc = enc ?? Utf8SinBom;
            byte[] datos = enc.GetBytes(texto);
            if (bom) datos = enc.GetPreamble().Concat(datos).ToArray();
            return new MemoryStream(datos);
        }

        private static ValidacionRowData Validar(string texto, Encoding enc = null, bool bom = false)
        {
            using (var s = Flujo(texto, enc, bom)) return RowDataCsv.Validar(s, CancellationToken.None);
        }

        private static List<string> Filas(string texto, Encoding enc = null, bool bom = false)
        {
            using (var s = Flujo(texto, enc, bom))
                return RowDataCsv.Filas(s).Select(f => f.Linea + "|" + f.Fecha.ToString("yyyy-MM-dd") + "|" + f.Pedido + "|" + f.CodProd + "|" + f.Cantidad).ToList();
        }

        // Valida y lee: la validacion debe ser correcta y devolver tantas filas como lee Filas.
        private static List<string> Correcto(string texto, Encoding enc = null, bool bom = false)
        {
            var v = Validar(texto, enc, bom);
            Assert.IsTrue(v.Correcta, "errores: " + string.Join(" ; ", v.Errores) + " / " + v.MensajeError);
            Assert.AreEqual(0, v.TotalErrores);
            Assert.IsNull(v.MensajeError);
            var filas = Filas(texto, enc, bom);
            Assert.AreEqual(v.FilasValidas, filas.Count);
            return filas;
        }

        // Una sola linea de datos (la 2) con error: devuelve el mensaje.
        private static string UnError(string linea)
        {
            var v = Validar(Cab + "\r\n" + linea + "\r\n");
            Assert.IsFalse(v.Correcta, linea);
            Assert.AreEqual(1, v.TotalErrores, linea + ": " + string.Join(" ; ", v.Errores));
            return v.Errores.Single();
        }

        // ---------- Finales de linea y lineas ignoradas ----------

        [TestMethod]
        public void FinalesDeLinea_CRLF_LF_YCR()
        {
            var esperado = new[] { "2|2023-01-01|100|A1|3", "3|2023-01-02|101|A2|-4" };
            foreach (string nl in new[] { "\r\n", "\n", "\r" })
            {
                CollectionAssert.AreEqual(esperado, Correcto(Cab + nl + "01/01/2023;100;A1;3" + nl + "02/01/2023;101;A2;-4" + nl), nl.Replace("\r", "CR").Replace("\n", "LF"));
                CollectionAssert.AreEqual(esperado, Correcto(Cab + nl + "01/01/2023;100;A1;3" + nl + "02/01/2023;101;A2;-4"), "sin salto final");
            }
        }

        [TestMethod]
        public void LineasEnBlancoYDeSoloSeparadores_SeIgnoran_ConservandoElNumeroDeLinea()
        {
            var filas = Correcto(Cab + "\r\n01/01/2023;100;A1;3\r\n\r\n   \r\n;;;\r\n ; ;\t;\r\n02/01/2023;101;A2;4\r\n\r\n\r\n;;;\r\n");
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3", "7|2023-01-02|101|A2|4" }, filas);
            // El numero de linea de un error cuenta las lineas ignoradas.
            var v = Validar(Cab + "\n\n01/01/2023;100;A1;3\n\n;;;\nmal;100;A1;3\n");
            Assert.AreEqual(1, v.TotalErrores);
            Assert.AreEqual("Línea 6: la fecha «mal» no tiene el formato dd/mm/aaaa.", v.Errores.Single());
        }

        [TestMethod]
        public void LaPrimeraLineaEsLaCabeceraAunqueParezcaDatos()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|101|A2|4" }, Correcto("01/01/2023;100;A1;3\r\n01/01/2023;101;A2;4\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3" }, Correcto("x;y\r\n01/01/2023;100;A1;3\r\n"));
        }

        // ---------- Comillas ----------

        [TestMethod]
        public void Comillas_ConSeparadorDentroYComillasEscapadas()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3" }, Correcto(Cab + "\r\n\"01/01/2023\";\"100\";\"A1\";\"3\"\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|1;0|A1|3" }, Correcto(Cab + "\r\n01/01/2023;\"1;0\";A1;3\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A\"B|3" }, Correcto(Cab + "\r\n01/01/2023;100;\"A\"\"B\";3\r\n"));
            // Una comilla en medio de un campo sin comillas es un caracter mas.
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A\"1|3" }, Correcto(Cab + "\r\n01/01/2023;100;A\"1;3\r\n"));
        }

        // ---------- Codificacion ----------

        [TestMethod]
        public void Codificacion_BomUtf8_Utf8SinBom_YAnsi()
        {
            string texto = Cab + "\r\n01/01/2023;100;CAFÉ;3\r\n01/01/2023;101;PEÑA;1\r\n";
            var esperado = new[] { "2|2023-01-01|100|CAFÉ|3", "3|2023-01-01|101|PEÑA|1" };
            CollectionAssert.AreEqual(esperado, Correcto(texto, Utf8SinBom, true), "UTF-8 con BOM");
            CollectionAssert.AreEqual(esperado, Correcto(texto, Utf8SinBom), "UTF-8 sin BOM");
            CollectionAssert.AreEqual(esperado, Correcto(texto, Ansi), "Windows-1252");
            CollectionAssert.AreEqual(esperado, Correcto(texto, Encoding.Unicode, true), "UTF-16 LE con BOM");
            CollectionAssert.AreEqual(esperado, Correcto(texto, Encoding.BigEndianUnicode, true), "UTF-16 BE con BOM");

            using (var s = Flujo(texto, Utf8SinBom)) Assert.AreEqual(65001, RowDataCsv.DetectarCodificacion(s).CodePage);
            using (var s = Flujo(texto, Ansi)) Assert.AreEqual(1252, RowDataCsv.DetectarCodificacion(s).CodePage);
            using (var s = Flujo(texto, Encoding.Unicode, true)) Assert.AreEqual(1200, RowDataCsv.DetectarCodificacion(s).CodePage);
        }

        [TestMethod]
        public void Codificacion_SecuenciaUtf8CortadaAlFinal_EsAnsi()
        {
            // "É" en UTF-8 es C3 89: un C3 suelto al final no es UTF-8 valido.
            byte[] datos = Utf8SinBom.GetBytes(Cab + "\r\n01/01/2023;100;A1;3\r\n").Concat(new byte[] { 0xC3 }).ToArray();
            using (var s = new MemoryStream(datos)) Assert.AreEqual(1252, RowDataCsv.DetectarCodificacion(s).CodePage);
        }

        // ---------- Fechas ----------

        [TestMethod]
        public void Fechas_ValidasEInvalidas()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3" }, Correcto(Cab + "\r\n1/1/2023;100;A1;3\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2024-02-29|100|A1|3" }, Correcto(Cab + "\r\n29/02/2024;100;A1;3\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-12-31|100|A1|3" }, Correcto(Cab + "\r\n 31/12/2023 ;100;A1;3\r\n"));
            foreach (string f in new[] { "2023-01-01", "01/01/23", "31/02/2023", "01/13/2023", "29/02/2023", "00/01/2023", "01-01-2023", "01.01.2023", "01/01/2023 10:30", "001/01/2023", "01/01/0001" })
                Assert.AreEqual("Línea 2: la fecha «" + f + "» no tiene el formato dd/mm/aaaa.", UnError(f + ";100;A1;3"), f);
            Assert.AreEqual("Línea 2: la fecha «» no tiene el formato dd/mm/aaaa.", UnError(";100;A1;3"));
        }

        // ---------- Columnas ----------

        [TestMethod]
        public void NumeroDeColumnas_Distinto_Error()
        {
            Assert.AreEqual("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 3.", UnError("01/01/2023;100;A1"));
            Assert.AreEqual("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 5.", UnError("01/01/2023;100;A1;3;x"));
            Assert.AreEqual("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 6.", UnError("01/01/2023;100;A1;3;;x"));
            Assert.AreEqual("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 1.", UnError("01/01/2023,100,A1,3"));
        }

        // Excel añade ';' al final: las columnas sobrantes VACIAS (o en blanco) al final de la fila se toleran.
        [TestMethod]
        public void ColumnasSobrantesVaciasAlFinal_SeToleran()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3", "3|2023-01-01|101|A2|4", "4|2023-01-01|102|A1|5", "5|2023-01-01|103|A2|6" },
                Correcto(Cab + ";\r\n01/01/2023;100;A1;3;\r\n01/01/2023;101;A2;4;;\r\n01/01/2023;102;A1;5; ; \r\n01/01/2023;103;A2;6;\"\"\r\n"));
        }

        // Solo digitos ASCII: '１' (ancho completo) o '١٢' (arabigos) son errores con su linea, nunca una excepcion.
        [TestMethod]
        public void DigitosNoAscii_ErrorConLinea()
        {
            Assert.AreEqual("Línea 2: la fecha «１/1/2023» no tiene el formato dd/mm/aaaa.", UnError("１/1/2023;100;A1;3"));
            Assert.AreEqual("Línea 2: la fecha «1/1/٢٠٢٣» no tiene el formato dd/mm/aaaa.", UnError("1/1/٢٠٢٣;100;A1;3"));
            Assert.AreEqual("Línea 2: la cantidad «١٢» no es un número entero.", UnError("01/01/2023;100;A1;١٢"));
            Assert.AreEqual("Línea 2: la cantidad «１２» no es un número entero.", UnError("01/01/2023;100;A1;１２"));
        }

        [TestMethod]
        public void Cantidad_LimitesDeInt()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|-2147483648", "3|2023-01-01|100|A1|2147483647" },
                Correcto(Cab + "\r\n01/01/2023;100;A1;-2147483648\r\n01/01/2023;100;A1;2147483647\r\n"));
            foreach (string c in new[] { "-2147483649", "2147483648", "99999999999999999999" })
                Assert.AreEqual("Línea 2: la cantidad «" + c + "» no es un número entero.", UnError("01/01/2023;100;A1;" + c), c);
        }

        // ---------- Casos limite del lector ----------

        // Una comilla sin cerrar llega hasta el final de la linea: el resto de separadores quedan dentro del campo.
        [TestMethod]
        public void ComillaSinCerrar_LlegaAlFinalDeLaLinea()
        {
            Assert.AreEqual("Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 2.", UnError("01/01/2023;\"100;A1;3"));
        }

        // No hay campos multilinea: un salto de linea dentro de comillas parte la fila en dos lineas fisicas
        // (dos errores de columnas, cada uno con su linea).
        [TestMethod]
        public void SaltoDeLineaDentroDeComillas_SeParteEnLineasFisicas()
        {
            var v = Validar(Cab + "\r\n01/01/2023;\"10\r\n0\";A1;3\r\n01/01/2023;101;A2;4\r\n");
            Assert.AreEqual(1, v.FilasValidas);
            Assert.AreEqual(2, v.TotalErrores);
            CollectionAssert.AreEqual(new[]
            {
                "Línea 2: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 2.",
                "Línea 3: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 3."
            }, v.Errores.ToList());
        }

        // Un byte no UTF-8 a mitad del fichero hace que TODO se lea como Windows-1252, igual en Validar y en Filas.
        [TestMethod]
        public void Utf8InvalidoAMitad_TodoWindows1252_ValidarYFilasCoherentes()
        {
            var bytes = new List<byte>(Utf8SinBom.GetBytes(Cab + "\r\n"));
            for (int i = 0; i < 3000; i++) bytes.AddRange(Utf8SinBom.GetBytes("01/01/2023;" + i + ";A1;1\r\n"));
            bytes.AddRange(Utf8SinBom.GetBytes("01/01/2023;X;CAF"));
            bytes.Add(0xE9); // 'é' en Windows-1252, no valido en UTF-8
            bytes.AddRange(Utf8SinBom.GetBytes(";2\r\n"));
            for (int i = 0; i < 3000; i++) bytes.AddRange(Utf8SinBom.GetBytes("01/01/2023;" + i + ";A2;1\r\n"));
            byte[] datos = bytes.ToArray();

            using (var s = new MemoryStream(datos)) Assert.AreEqual(1252, RowDataCsv.DetectarCodificacion(s).CodePage);
            ValidacionRowData v;
            using (var s = new MemoryStream(datos)) v = RowDataCsv.Validar(s, CancellationToken.None);
            List<FilaRowData> filas;
            using (var s = new MemoryStream(datos)) filas = RowDataCsv.Filas(s).ToList();
            Assert.IsTrue(v.Correcta);
            Assert.AreEqual(6001, v.FilasValidas);
            Assert.AreEqual(v.FilasValidas, filas.Count);
            Assert.AreEqual("CAFé", filas[3000].CodProd);
            Assert.AreEqual(3002, filas[3000].Linea);
        }

        // Flujo que cancela el token cuando se ha leido mas de la mitad de la pasada de lectura (tras la deteccion).
        private sealed class FlujoQueCancela : MemoryStream
        {
            private readonly CancellationTokenSource cts;
            private readonly long umbral;
            public long Leidos;
            public FlujoQueCancela(byte[] datos, CancellationTokenSource cts) : base(datos)
            {
                this.cts = cts;
                umbral = datos.Length + datos.Length / 2; // deteccion completa + media pasada de validacion
            }
            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = base.Read(buffer, offset, count);
                Leidos += n;
                if (Leidos > umbral) cts.Cancel();
                return n;
            }
        }

        [TestMethod]
        public void Validar_CanceladoAMitadDeLaPasada()
        {
            var sb = new StringBuilder(Cab + "\r\n");
            for (int i = 0; i < 200000; i++) sb.Append("01/01/2023;").Append(i).Append(";A1;1\r\n");
            byte[] datos = Utf8SinBom.GetBytes(sb.ToString());
            using (var cts = new CancellationTokenSource())
            using (var s = new FlujoQueCancela(datos, cts))
            {
                try
                {
                    RowDataCsv.Validar(s, cts.Token);
                    Assert.Fail("debe cancelarse");
                }
                catch (OperationCanceledException) { }
                Assert.IsTrue(cts.IsCancellationRequested);
                Assert.IsTrue(s.Leidos < 2L * datos.Length, "se detiene antes de terminar la pasada: leidos " + s.Leidos + " de " + 2L * datos.Length);
            }
        }

        // ---------- Cantidad ----------

        [TestMethod]
        public void Cantidad_EnteroConSigno()
        {
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|-4", "3|2023-01-01|100|A2|3", "4|2023-01-01|100|A3|2147483647", "5|2023-01-01|100|A4|5" },
                Correcto(Cab + "\r\n01/01/2023;100;A1;-4\r\n01/01/2023;100;A2; 3 \r\n01/01/2023;100;A3;2147483647\r\n01/01/2023;100;A4;+5\r\n"));
            foreach (string c in new[] { "1,5", "1.5", "abc", "1.000", "2147483648", "1e3", "- 4" })
                Assert.AreEqual("Línea 2: la cantidad «" + c + "» no es un número entero.", UnError("01/01/2023;100;A1;" + c), c);
            Assert.AreEqual("Línea 2: la cantidad «» no es un número entero.", UnError("01/01/2023;100;A1;"));
        }

        // ---------- Pedido y codigo ----------

        [TestMethod]
        public void PedidoYCodigo_VaciosOMasDe50Caracteres_Error_50Valido()
        {
            Assert.AreEqual("Línea 2: el número de pedido está vacío.", UnError("01/01/2023;;A1;3"));
            Assert.AreEqual("Línea 2: el número de pedido está vacío.", UnError("01/01/2023;   ;A1;3"));
            Assert.AreEqual("Línea 2: el código de producto está vacío.", UnError("01/01/2023;100;;3"));
            Assert.AreEqual("Línea 2: el código de producto está vacío.", UnError("01/01/2023;100;\"\";3"));
            Assert.AreEqual("Línea 2: el número de pedido supera los 50 caracteres.", UnError("01/01/2023;" + new string('P', 51) + ";A1;3"));
            Assert.AreEqual("Línea 2: el código de producto supera los 50 caracteres.", UnError("01/01/2023;100;" + new string('Z', 51) + ";3"));
            string p50 = new string('P', 50), c50 = new string('Z', 50);
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|" + p50 + "|" + c50 + "|3" }, Correcto(Cab + "\r\n01/01/2023;" + p50 + ";" + c50 + ";3\r\n"));
            // Los espacios de los extremos se recortan (como el codigo del maestro) ANTES de comprobar vacio y longitud.
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|100|A1|3" }, Correcto(Cab + "\r\n01/01/2023;100; A1 ;3\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|P 1|A 1|3" }, Correcto(Cab + "\r\n01/01/2023;  P 1 ;\" A 1 \";3\r\n"));
            CollectionAssert.AreEqual(new[] { "2|2023-01-01|" + p50 + "|" + c50 + "|3" }, Correcto(Cab + "\r\n01/01/2023;  " + p50 + "  ; " + c50 + " ;3\r\n"));
        }

        // ---------- Tope de longitud de linea ----------

        [TestMethod]
        public void LineaDemasiadoLarga_ErrorSinCargarlaEnMemoria()
        {
            const string larga = "es demasiado larga (más de 65.536 caracteres).";
            // Un fichero de 200.000 caracteres sin saltos de linea: la "cabecera" es la linea 1.
            var v = Validar(new string('x', 200000));
            Assert.IsFalse(v.Correcta);
            CollectionAssert.AreEqual(new[] { "Línea 1: " + larga }, v.Errores.ToList());
            // Una linea de datos larga entre lineas normales: error con su numero y se sigue validando el resto.
            v = Validar(Cab + "\r\n01/01/2023;100;A1;3\r\n01/01/2023;" + new string('p', 200000) + ";A1;3\r\n01/01/2023;101;A1;x\r\n01/01/2023;102;A1;4");
            Assert.AreEqual(2, v.TotalErrores);
            CollectionAssert.AreEqual(new[] { "Línea 3: " + larga, "Línea 4: la cantidad «x» no es un número entero." }, v.Errores.ToList());
            Assert.AreEqual(2, v.FilasValidas);
            // Exactamente 65.536 caracteres: no es "demasiado larga" (es otro error: el pedido supera 50).
            string linea65536 = "01/01/2023;" + new string('p', 65536 - "01/01/2023;;A1;3".Length) + ";A1;3";
            Assert.AreEqual(65536, linea65536.Length);
            Assert.AreEqual("Línea 2: el número de pedido supera los 50 caracteres.", UnError(linea65536));
            Assert.AreEqual("Línea 2: " + larga, UnError(linea65536 + "3"));
            // Pasada 2 con una linea larga (el fichero cambio): InvalidDataException con el mensaje.
            try
            {
                Filas(Cab + "\n" + new string('y', 70000) + "\n");
                Assert.Fail("se esperaba InvalidDataException");
            }
            catch (InvalidDataException e) { Assert.AreEqual("Línea 2: " + larga, e.Message); }
        }

        // Lector que entrega como mucho n caracteres por lectura (parte los CRLF entre lecturas).
        private sealed class LectorTrozos : TextReader
        {
            private readonly string texto;
            private readonly int n;
            private int pos;
            public LectorTrozos(string texto, int n) { this.texto = texto; this.n = n; }
            public override int Read(char[] buffer, int index, int count)
            {
                int c = Math.Min(Math.Min(count, n), texto.Length - pos);
                texto.CopyTo(pos, buffer, index, c);
                pos += c;
                return c;
            }
        }

        private static List<string> LeerLineas(string texto, int trozo)
        {
            var lector = new RowDataCsv.LectorLineas(new LectorTrozos(texto, trozo));
            var r = new List<string>();
            string linea;
            bool larga;
            while (lector.Siguiente(out linea, out larga)) r.Add(larga ? "<larga>" : linea);
            return r;
        }

        [TestMethod]
        public void LectorLineas_IgualQueReadLine_ConCrLfPartidosEntreLecturas()
        {
            foreach (string texto in new[] { "", "a", "a\r\nb", "a\r\nb\r\n", "a\nb\n", "a\rb\r", "\r\n\r\n", "\n\n", "\r\r\n\n", "x\r", "x\r\n", "ab\r\ncd\ref\ngh" })
            {
                var esperado = new List<string>();
                using (var sr = new StringReader(texto)) { string l; while ((l = sr.ReadLine()) != null) esperado.Add(l); }
                foreach (int trozo in new[] { 1, 2, 3, 1000 })
                    CollectionAssert.AreEqual(esperado, LeerLineas(texto, trozo), "[" + texto.Replace("\r", "\\r").Replace("\n", "\\n") + "] trozo " + trozo);
            }
            // Una linea larga se marca y la siguiente se lee normal, aunque el salto caiga entre lecturas.
            CollectionAssert.AreEqual(new[] { "a", "<larga>", "b" }, LeerLineas("a\r\n" + new string('x', 70000) + "\r\nb", 7));
        }

        // ---------- Sin datos ----------

        [TestMethod]
        public void SoloCabeceraOVacio_ErrorSinLineasDeDatos()
        {
            const string sinDatos = "El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).";
            foreach (string t in new[] { "", Cab, Cab + "\r\n", Cab + "\r\n\r\n;;;\r\n  \r\n" })
            {
                var v = Validar(t);
                Assert.IsFalse(v.Correcta, "[" + t + "]");
                Assert.AreEqual(0, v.FilasValidas);
                Assert.AreEqual(0, v.TotalErrores);
                Assert.AreEqual(sinDatos, v.MensajeError, "[" + t + "]");
            }
            Assert.AreEqual(sinDatos, Validar("", Utf8SinBom, true).MensajeError, "solo BOM");
        }

        // ---------- Mensaje completo ----------

        [TestMethod]
        public void Errores_HastaDiezYElResto()
        {
            var sb = new StringBuilder(Cab + "\r\n");
            for (int i = 0; i < 25; i++) sb.Append(i % 2 == 0 ? "01/01/2023;100;A1;3\r\n" : "01/01/2023;100;A1;x" + i + "\r\n");
            var v = Validar(sb.ToString());
            Assert.IsFalse(v.Correcta);
            Assert.AreEqual(13, v.FilasValidas);
            Assert.AreEqual(12, v.TotalErrores);
            Assert.AreEqual(10, v.Errores.Count);
            Assert.AreEqual("Línea 3: la cantidad «x1» no es un número entero.", v.Errores[0]);
            Assert.AreEqual("Línea 21: la cantidad «x19» no es un número entero.", v.Errores[9]);
            StringAssert.StartsWith(v.MensajeError, "El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: la cantidad «x1» no es un número entero; Línea 5: la cantidad «x3» no es un número entero; ");
            StringAssert.EndsWith(v.MensajeError, "; Línea 21: la cantidad «x19» no es un número entero (y 2 más).");
        }

        [TestMethod]
        public void Errores_DiezOMenos_SinElResto()
        {
            var v = Validar(Cab + "\r\n01/01/2023;100;A1;3\r\nmal;100;A1;3\r\n01/01/2023;;A1;3\r\n");
            Assert.AreEqual(2, v.TotalErrores);
            Assert.AreEqual("El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. " +
                            "Línea 3: la fecha «mal» no tiene el formato dd/mm/aaaa; Línea 4: el número de pedido está vacío.", v.MensajeError);
        }

        // ---------- Cancelacion y progreso ----------

        [TestMethod]
        public void Validar_Cancelable_YConProgreso()
        {
            var sb = new StringBuilder(Cab + "\r\n");
            for (int i = 0; i < 50000; i++) sb.Append("01/01/2023;").Append(i).Append(";A1;1\r\n");
            string texto = sb.ToString();
            var progresos = new List<int>();
            using (var s = Flujo(texto))
            {
                var v = RowDataCsv.Validar(s, CancellationToken.None, progresos.Add);
                Assert.AreEqual(50000, v.FilasValidas);
            }
            Assert.IsTrue(progresos.Count > 1, "debe informar del progreso");
            Assert.AreEqual(100, progresos.Last());
            CollectionAssert.AreEqual(progresos.OrderBy(p => p).ToList(), progresos, "el progreso no retrocede");

            using (var cts = new CancellationTokenSource())
            using (var s = Flujo(texto))
            {
                cts.Cancel();
                try
                {
                    RowDataCsv.Validar(s, cts.Token);
                    Assert.Fail("debe cancelarse");
                }
                catch (OperationCanceledException) { }
            }
        }
    }
}
