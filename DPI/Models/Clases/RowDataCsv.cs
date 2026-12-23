using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DPI.Models.Clases
{
    /// <summary>Fila válida del CSV de RowData (Linea = número de línea física en el fichero; la cabecera es la 1).</summary>
    public sealed class FilaRowData
    {
        public int Linea { get; set; }
        public DateTime Fecha { get; set; }
        public string Pedido { get; set; }
        public string CodProd { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>Resultado de la pasada de validación del CSV de RowData.</summary>
    public sealed class ValidacionRowData
    {
        internal ValidacionRowData(int filasValidas, IReadOnlyList<string> errores, int totalErrores)
        {
            FilasValidas = filasValidas;
            Errores = errores;
            TotalErrores = totalErrores;
        }

        public int FilasValidas { get; }

        /// <summary>Los primeros errores (como mucho RowDataCsv.MaximoErroresMostrados), con número de línea y causa.</summary>
        public IReadOnlyList<string> Errores { get; }

        public int TotalErrores { get; }

        /// <summary>Se puede importar: sin errores y con al menos una fila de datos.</summary>
        public bool Correcta => TotalErrores == 0 && FilasValidas > 0;

        /// <summary>Mensaje para el usuario (sin el prefijo "Error: "), o null si la validación es correcta.</summary>
        public string MensajeError
        {
            get
            {
                if (TotalErrores > 0)
                {
                    string resto = TotalErrores > Errores.Count ? " (y " + (TotalErrores - Errores.Count) + " más)" : "";
                    return "El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. " +
                           string.Join("; ", Errores.Select(e => e.TrimEnd('.'))) + resto + ".";
                }
                return FilasValidas == 0 ? RowDataCsv.MensajeSinDatos : null;
            }
        }
    }

    /// <summary>
    /// Lectura y validación del CSV de RowData (fecha;pedido;codProd;cantidad, separador ';'), sin base de datos.
    /// Codificación: BOM (UTF-8/UTF-16) respetado; sin BOM, UTF-8 estricto y, si no es UTF-8 válido, Windows-1252.
    /// Finales de línea CRLF, LF o CR. La primera línea es la cabecera (se ignora su contenido); las líneas vacías o
    /// de solo separadores/espacios se ignoran. Campos entre comillas dobles con ';' dentro y comillas escapadas ("");
    /// no hay campos multilínea (un salto de línea dentro de comillas parte la fila). Columnas sobrantes vacías al final
    /// de la fila se toleran. Números solo con dígitos ASCII.
    /// Se usa en dos pasadas sobre el mismo fichero: Validar (todo el fichero, en streaming) y, si es correcto, Filas.
    /// </summary>
    public static class RowDataCsv
    {
        public const int MaximoErroresMostrados = 10;
        public const int LongitudMaxima = 50;
        // Tope de caracteres por línea (una más larga es un error y no se carga en memoria).
        public const int LongitudMaximaLinea = 65536;
        public const string MensajeSinDatos = "El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).";

        private const int TamanoBuffer = 1 << 16;
        private const int LongitudMaximaValorEnMensaje = 40;
        // Solo dígitos ASCII ([0-9], no \d, que admite dígitos Unicode que int.Parse no entiende).
        private static readonly Regex PatronFecha = new Regex(@"^([0-9]{1,2})/([0-9]{1,2})/([0-9]{4})$", RegexOptions.CultureInvariant);
        private static readonly Regex PatronEntero = new Regex(@"^[+-]?[0-9]+$", RegexOptions.CultureInvariant);
        // Rango de datetime de SQL Server.
        private const int AnioMinimo = 1753;

        /// <summary>
        /// Detecta la codificación leyendo el flujo (que debe permitir Seek) y lo deja en la posición inicial.
        /// </summary>
        public static Encoding DetectarCodificacion(Stream flujo)
        {
            flujo.Position = 0;
            try
            {
                int bomLongitud;
                Encoding conBom = CodificacionPorBom(flujo, out bomLongitud);
                if (conBom != null) return conBom;

                flujo.Position = 0;
                var decodificador = new UTF8Encoding(false, true).GetDecoder();
                var bytes = new byte[TamanoBuffer];
                var chars = new char[TamanoBuffer + 4];
                try
                {
                    int leidos;
                    while ((leidos = flujo.Read(bytes, 0, bytes.Length)) > 0)
                        decodificador.GetChars(bytes, 0, leidos, chars, 0, false);
                    decodificador.GetChars(bytes, 0, 0, chars, 0, true); // secuencia cortada al final
                    return new UTF8Encoding(false);
                }
                catch (DecoderFallbackException)
                {
                    return Encoding.GetEncoding(1252);
                }
            }
            finally
            {
                flujo.Position = 0;
            }
        }

        // Codificación indicada por el BOM (o null) y su longitud en bytes. Deja el flujo detrás de los bytes leídos.
        private static Encoding CodificacionPorBom(Stream flujo, out int longitud)
        {
            var b = new byte[3];
            int n = 0, r;
            while (n < 3 && (r = flujo.Read(b, n, 3 - n)) > 0) n += r;
            if (n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { longitud = 3; return new UTF8Encoding(false); }
            if (n >= 2 && b[0] == 0xFF && b[1] == 0xFE) { longitud = 2; return new UnicodeEncoding(false, false); }
            if (n >= 2 && b[0] == 0xFE && b[1] == 0xFF) { longitud = 2; return new UnicodeEncoding(true, false); }
            longitud = 0;
            return null;
        }

        // Lector de texto colocado detrás del BOM (si lo hay) con la codificación detectada.
        private static StreamReader Lector(Stream flujo)
        {
            Encoding codificacion = DetectarCodificacion(flujo);
            int bom;
            flujo.Position = 0;
            CodificacionPorBom(flujo, out bom);
            flujo.Position = bom;
            return new StreamReader(flujo, codificacion, false, TamanoBuffer, true);
        }

        /// <summary>
        /// Pasada 1: valida todo el fichero sin cargarlo en memoria. El progreso (0-100) se informa por la posición
        /// leída del flujo. Cancelable. No cierra el flujo (Filas lo vuelve a leer desde el principio).
        /// </summary>
        public static ValidacionRowData Validar(Stream flujo, CancellationToken cancellationToken, Action<int> progreso = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var errores = new List<string>();
            int totalErrores = 0, filasValidas = 0, ultimoProgreso = -1;
            long longitud = flujo.Length;

            using (var lector = Lector(flujo))
            {
                var lineas = new LectorLineas(lector);
                int numero = 0;
                string linea;
                bool demasiadoLarga;
                while (lineas.Siguiente(out linea, out demasiadoLarga))
                {
                    numero++;
                    if ((numero & 0x3FF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (progreso != null && longitud > 0)
                        {
                            int p = (int)Math.Min(99, flujo.Position * 100 / longitud);
                            if (p > ultimoProgreso) { ultimoProgreso = p; progreso(p); }
                        }
                    }
                    if (demasiadoLarga)
                    {
                        // También la cabecera: una "línea" enorme suele ser un fichero sin saltos de línea.
                        totalErrores++;
                        if (errores.Count < MaximoErroresMostrados) errores.Add(MensajeLineaLarga(numero));
                        continue;
                    }
                    if (numero == 1) continue; // cabecera

                    FilaRowData fila;
                    string error;
                    if (!Analizar(linea, numero, out fila, out error)) continue; // línea ignorada
                    if (error == null) { filasValidas++; continue; }
                    totalErrores++;
                    if (errores.Count < MaximoErroresMostrados) errores.Add(error);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            progreso?.Invoke(100);
            return new ValidacionRowData(filasValidas, errores.AsReadOnly(), totalErrores);
        }

        /// <summary>
        /// Pasada 2: las filas de datos del fichero, en orden y en streaming. Se usa tras una validación correcta;
        /// si encuentra una fila no válida (el fichero cambió entre pasadas) lanza InvalidDataException.
        /// </summary>
        public static IEnumerable<FilaRowData> Filas(Stream flujo)
        {
            using (var lector = Lector(flujo))
            {
                var lineas = new LectorLineas(lector);
                int numero = 0;
                string linea;
                bool demasiadoLarga;
                while (lineas.Siguiente(out linea, out demasiadoLarga))
                {
                    numero++;
                    if (demasiadoLarga) throw new InvalidDataException(MensajeLineaLarga(numero));
                    if (numero == 1) continue;
                    FilaRowData fila;
                    string error;
                    if (!Analizar(linea, numero, out fila, out error)) continue;
                    if (error != null) throw new InvalidDataException(error);
                    yield return fila;
                }
            }
        }

        // false si la línea se ignora (vacía o solo separadores/espacios). Si es de datos: fila o error (uno, el primero).
        private static bool Analizar(string linea, int numero, out FilaRowData fila, out string error)
        {
            fila = null;
            error = null;
            if (EsLineaVacia(linea)) return false;

            List<string> campos = Campos(linea);
            // Columnas sobrantes al final (Excel añade ';'): se toleran si están todas vacías o en blanco.
            if (campos.Count > 4 && campos.Skip(4).All(c => c.Trim().Length == 0))
                campos.RemoveRange(4, campos.Count - 4);
            if (campos.Count != 4)
            {
                error = "Línea " + numero + ": se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay " + campos.Count + ".";
                return true;
            }

            DateTime fecha;
            string textoFecha = campos[0].Trim();
            if (!LeerFecha(textoFecha, out fecha))
            {
                error = "Línea " + numero + ": la fecha «" + Recortar(textoFecha) + "» no tiene el formato dd/mm/aaaa.";
                return true;
            }

            // Sin los espacios de los extremos (como el código del maestro), antes de comprobar vacío y longitud.
            string pedido = campos[1].Trim(), codProd = campos[2].Trim();
            error = ErrorTexto(pedido, numero, "el número de pedido") ?? ErrorTexto(codProd, numero, "el código de producto");
            if (error != null) return true;

            int cantidad;
            string textoCantidad = campos[3].Trim();
            if (!PatronEntero.IsMatch(textoCantidad) ||
                !int.TryParse(textoCantidad, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out cantidad))
            {
                error = "Línea " + numero + ": la cantidad «" + Recortar(textoCantidad) + "» no es un número entero.";
                return true;
            }

            fila = new FilaRowData { Linea = numero, Fecha = fecha, Pedido = pedido, CodProd = codProd, Cantidad = cantidad };
            return true;
        }

        private static string MensajeLineaLarga(int numero)
        {
            return "Línea " + numero + ": es demasiado larga (más de 65.536 caracteres).";
        }

        /// <summary>
        /// Lee líneas (fin CRLF, LF o CR, como StreamReader.ReadLine) con un tope de LongitudMaximaLinea caracteres: de
        /// una línea más larga no se guarda nada (se descarta hasta el siguiente salto) y se indica con demasiadoLarga,
        /// así un fichero sin saltos de línea no agota la memoria.
        /// </summary>
        internal sealed class LectorLineas
        {
            private readonly TextReader _lector;
            private readonly char[] _buffer = new char[TamanoBuffer];
            private readonly StringBuilder _linea = new StringBuilder();
            private int _posicion, _longitud;
            private bool _saltarLf;

            public LectorLineas(TextReader lector) { _lector = lector; }

            // false al llegar al final. Si demasiadoLarga, linea es null.
            public bool Siguiente(out string linea, out bool demasiadoLarga)
            {
                _linea.Clear();
                demasiadoLarga = false;
                bool hayDatos = false;
                while (true)
                {
                    if (_posicion >= _longitud)
                    {
                        _longitud = _lector.Read(_buffer, 0, _buffer.Length);
                        _posicion = 0;
                        if (_longitud <= 0)
                        {
                            _longitud = 0;
                            _saltarLf = false;
                            linea = hayDatos && !demasiadoLarga ? _linea.ToString() : null;
                            return hayDatos;
                        }
                    }
                    if (_saltarLf)
                    {
                        // CRLF partido entre dos lecturas del buffer.
                        _saltarLf = false;
                        if (_buffer[_posicion] == '\n') { _posicion++; continue; }
                    }
                    hayDatos = true;
                    int inicio = _posicion;
                    while (_posicion < _longitud && _buffer[_posicion] != '\n' && _buffer[_posicion] != '\r') _posicion++;
                    int n = _posicion - inicio;
                    if (!demasiadoLarga)
                    {
                        if (_linea.Length + n > LongitudMaximaLinea) { demasiadoLarga = true; _linea.Clear(); }
                        else _linea.Append(_buffer, inicio, n);
                    }
                    if (_posicion < _longitud)
                    {
                        char fin = _buffer[_posicion++];
                        if (fin == '\r')
                        {
                            if (_posicion < _longitud) { if (_buffer[_posicion] == '\n') _posicion++; }
                            else _saltarLf = true;
                        }
                        linea = demasiadoLarga ? null : _linea.ToString();
                        return true;
                    }
                }
            }
        }

        private static bool EsLineaVacia(string linea)
        {
            foreach (char c in linea)
                if (c != ';' && !char.IsWhiteSpace(c)) return false;
            return true;
        }

        private static string ErrorTexto(string valor, int numero, string nombre)
        {
            if (valor.Trim().Length == 0) return "Línea " + numero + ": " + nombre + " está vacío.";
            if (valor.Length > LongitudMaxima) return "Línea " + numero + ": " + nombre + " supera los " + LongitudMaxima + " caracteres.";
            return null;
        }

        private static bool LeerFecha(string texto, out DateTime fecha)
        {
            fecha = default(DateTime);
            Match m = PatronFecha.Match(texto);
            if (!m.Success) return false;
            int dia = int.Parse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            int mes = int.Parse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            int anio = int.Parse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            if (anio < AnioMinimo || mes < 1 || mes > 12 || dia < 1 || dia > DateTime.DaysInMonth(anio, mes)) return false;
            fecha = new DateTime(anio, mes, dia);
            return true;
        }

        // Valor a mostrar en un mensaje: acotado para que un campo enorme no desborde el estado.
        private static string Recortar(string valor)
        {
            return valor.Length <= LongitudMaximaValorEnMensaje ? valor : valor.Substring(0, LongitudMaximaValorEnMensaje) + "…";
        }

        // Separa por ';' respetando comillas dobles al inicio del campo ("" = comilla). Una comilla sin cerrar llega
        // hasta el final de la línea; una comilla en medio de un campo sin comillas es un carácter más.
        private static List<string> Campos(string linea)
        {
            var campos = new List<string>(4);
            var actual = new StringBuilder();
            int i = 0, n = linea.Length;
            while (true)
            {
                actual.Clear();
                if (i < n && linea[i] == '"')
                {
                    i++;
                    while (i < n)
                    {
                        char c = linea[i];
                        if (c == '"')
                        {
                            if (i + 1 < n && linea[i + 1] == '"') { actual.Append('"'); i += 2; continue; }
                            i++;
                            break;
                        }
                        actual.Append(c);
                        i++;
                    }
                    // Lo que haya entre la comilla de cierre y el separador se conserva.
                    while (i < n && linea[i] != ';') actual.Append(linea[i++]);
                }
                else
                {
                    while (i < n && linea[i] != ';') actual.Append(linea[i++]);
                }
                campos.Add(actual.ToString());
                if (i >= n) break;
                i++; // separador
            }
            return campos;
        }
    }
}
