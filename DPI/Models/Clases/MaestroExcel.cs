using ExcelDataReader;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DPI.Models.Clases
{
    /// <summary>Artículo válido del maestro (Fila = número de fila en la hoja de Excel; la cabecera es la 1).</summary>
    public sealed class ArticuloMaestro
    {
        public string Hoja { get; set; }
        public int Fila { get; set; }
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        public int Peso { get; set; }
    }

    /// <summary>Resultado de la validación del maestro: artículos (solo si es correcta), avisos y errores.</summary>
    public sealed class ValidacionMaestro
    {
        private readonly string _mensajeError;

        internal ValidacionMaestro(IReadOnlyList<ArticuloMaestro> articulos, IReadOnlyList<string> avisos,
                                   IReadOnlyList<string> errores, int totalErrores, string mensajeError)
        {
            Articulos = articulos;
            Avisos = avisos;
            Errores = errores;
            TotalErrores = totalErrores;
            _mensajeError = mensajeError;
        }

        /// <summary>Artículos a importar, en el orden del libro (vacío si la validación no es correcta).</summary>
        public IReadOnlyList<ArticuloMaestro> Articulos { get; }

        /// <summary>Avisos para el usuario (pesos redondeados, pesos 0); no impiden importar.</summary>
        public IReadOnlyList<string> Avisos { get; }

        /// <summary>Los primeros errores de fila (como mucho MaestroExcel.MaximoErroresMostrados), con hoja y fila.</summary>
        public IReadOnlyList<string> Errores { get; }

        public int TotalErrores { get; }

        /// <summary>Mensaje para el usuario (sin el prefijo "Error: "), o null si se puede importar.</summary>
        public string MensajeError => _mensajeError;

        public bool Correcta => _mensajeError == null;
    }

    /// <summary>
    /// Lectura y validación del maestro de artículos en Excel, sin base de datos.
    /// Cada hoja se lee por NOMBRE de cabecera (fila 1): CodProd, Descripcion (o Descripción) y Peso, sin distinguir
    /// mayúsculas y sin los espacios de los extremos; otras columnas se ignoran, en cualquier orden. Una hoja sin datos
    /// o sin columnas se ignora; una hoja con datos sin las tres columnas, o con alguna repetida, es un error. Las filas con las tres columnas
    /// vacías se ignoran. Se valida todo el libro (hasta 10 errores mostrados) y los códigos duplicados (sin
    /// mayúsculas ni espacios, también entre hojas) antes de tocar la BD. El peso decimal se redondea al entero más
    /// próximo (los ,5 alejándose del cero) y se avisa.
    /// </summary>
    public static class MaestroExcel
    {
        public const int MaximoErroresMostrados = 10;
        public const int LongitudMaximaCodigo = 50;
        public const int LongitudMaximaDescripcion = 100;
        public const string MensajeSinArticulos = "El archivo no contiene artículos.";
        public const string MensajeNoEsExcel = "El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).";

        // Propiedad de cada hoja leída por LeerExcel: número de fila de Excel de cada fila de datos (int[]).
        private const string PropiedadFilasExcel = "DPI.FilasExcel";
        private const int LongitudMaximaValorEnMensaje = 40;
        // Texto numérico: entero o con punto decimal (invariante), solo dígitos ASCII.
        private static readonly Regex PatronNumero = new Regex(@"^[+-]?[0-9]+(\.[0-9]+)?$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Lee todas las hojas del libro (.xls, .xlsx o .xlsm; ExcelDataReader detecta el formato) con la primera fila
        /// como cabecera. Guarda en cada hoja el número de fila de Excel de cada fila de datos. Si no es un libro de
        /// Excel lanza InvalidDataException con MensajeNoEsExcel.
        /// </summary>
        public static DataSet LeerExcel(byte[] fileBytes)
        {
            var filasPorHoja = new List<List<int>>();
            DataSet datos;
            try
            {
                using (var memoryStream = new MemoryStream(fileBytes))
                using (var reader = ExcelReaderFactory.CreateReader(memoryStream))
                {
                    datos = reader.AsDataSet(new ExcelDataSetConfiguration()
                    {
                        ConfigureDataTable = (_) =>
                        {
                            var filas = new List<int>();
                            filasPorHoja.Add(filas);
                            return new ExcelDataTableConfiguration()
                            {
                                UseHeaderRow = true,
                                // Se llama con cada fila de datos que se lee, en orden (las vacías intermedias se añaden
                                // después a la tabla en su sitio; las vacías del final no): Depth es su índice en la hoja.
                                FilterRow = fila => { filas.Add(fila.Depth + 1); return true; }
                            };
                        }
                    });
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                throw new InvalidDataException(MensajeNoEsExcel, ex);
            }

            for (int i = 0; i < datos.Tables.Count && i < filasPorHoja.Count; i++)
                datos.Tables[i].ExtendedProperties[PropiedadFilasExcel] = filasPorHoja[i].ToArray();
            return datos;
        }

        // Filas revisadas entre dos avisos de progreso de la validación.
        private const int FilasPorAvisoDeProgreso = 5000;

        /// <summary>Valida el libro entero (sin BD). Las hojas sin el número de fila de Excel cuentan la fila i como i + 2.</summary>
        public static ValidacionMaestro Validar(DataSet datos)
        {
            return Validar(datos, null);
        }

        /// <summary>
        /// Igual que Validar(datos); si se da alAvanzar, lo llama con (filas revisadas, total de filas del libro) cada
        /// 5.000 filas y al terminar de recorrer el libro (no si la validación termina antes por un error de hoja).
        /// </summary>
        public static ValidacionMaestro Validar(DataSet datos, Action<int, int> alAvanzar)
        {
            var articulos = new List<ArticuloMaestro>();
            var errores = new List<string>();
            int totalErrores = 0, redondeados = 0, ceros = 0;
            int totalFilas = datos.Tables.Cast<DataTable>().Sum(h => h.Rows.Count), revisadas = 0, informadas = 0;

            foreach (DataTable hoja in datos.Tables)
            {
                if (!TieneDatos(hoja)) { revisadas += hoja.Rows.Count; continue; }
                List<DataColumn> colsCodigo = Columnas(hoja, "CodProd"),
                                 colsDescripcion = Columnas(hoja, "Descripcion", "Descripción"),
                                 colsPeso = Columnas(hoja, "Peso");
                string repetida = colsCodigo.Count > 1 ? "CodProd" : colsDescripcion.Count > 1 ? "Descripcion" : colsPeso.Count > 1 ? "Peso" : null;
                if (repetida != null)
                    return Fallo("La hoja «" + hoja.TableName + "» tiene la columna " + repetida + " repetida.");
                if (colsCodigo.Count == 0 || colsDescripcion.Count == 0 || colsPeso.Count == 0)
                    return Fallo("La hoja «" + hoja.TableName + "» no tiene las columnas obligatorias CodProd, Descripcion y Peso.");
                DataColumn colCodigo = colsCodigo[0], colDescripcion = colsDescripcion[0], colPeso = colsPeso[0];

                var filasExcel = hoja.ExtendedProperties[PropiedadFilasExcel] as int[];
                for (int i = 0; i < hoja.Rows.Count; i++)
                {
                    if (alAvanzar != null && ++revisadas % FilasPorAvisoDeProgreso == 0)
                        alAvanzar(informadas = revisadas, totalFilas);
                    DataRow fila = hoja.Rows[i];
                    object codigo = fila[colCodigo], descripcion = fila[colDescripcion], peso = fila[colPeso];
                    if (EstaVacio(codigo) && EstaVacio(descripcion) && EstaVacio(peso)) continue;

                    int numero = filasExcel != null && i < filasExcel.Length ? filasExcel[i] : i + 2;
                    ArticuloMaestro articulo;
                    bool redondeado;
                    string error = Analizar(hoja.TableName, numero, codigo, descripcion, peso, out articulo, out redondeado);
                    if (error != null)
                    {
                        totalErrores++;
                        if (errores.Count < MaximoErroresMostrados) errores.Add(error);
                        continue;
                    }
                    if (redondeado) redondeados++;
                    if (articulo.Peso == 0) ceros++;
                    articulos.Add(articulo);
                }
            }
            if (alAvanzar != null && informadas != revisadas) alAvanzar(revisadas, totalFilas);

            if (totalErrores > 0)
            {
                string resto = totalErrores > errores.Count ? " (y " + (totalErrores - errores.Count) + " más)" : "";
                return Fallo("El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. " +
                             string.Join("; ", errores.Select(e => e.TrimEnd('.'))) + resto + ".", errores, totalErrores);
            }
            if (articulos.Count == 0) return Fallo(MensajeSinArticulos);

            List<string> duplicados = Duplicados(articulos.Select(a => a.Codigo));
            if (duplicados.Count > 0) return Fallo(MensajeDuplicados(duplicados));

            var avisos = new List<string>();
            if (redondeados == 1) avisos.Add("1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo.");
            else if (redondeados > 1) avisos.Add(redondeados + " artículos tenían un peso con decimales y se han redondeado al entero más próximo.");
            if (ceros == 1) avisos.Add("1 artículo ha quedado con peso 0.");
            else if (ceros > 1) avisos.Add(ceros + " artículos han quedado con peso 0.");
            return new ValidacionMaestro(articulos.AsReadOnly(), avisos.AsReadOnly(), new string[0], 0, null);
        }

        /// <summary>
        /// Códigos repetidos comparando como la BD (sin mayúsculas ni espacios finales), en orden de aparición
        /// (se muestra la primera forma de cada uno).
        /// </summary>
        public static List<string> Duplicados(IEnumerable<string> codigos)
        {
            return codigos.Select(c => c.TrimEnd())
                .GroupBy(c => c, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();
        }

        public static string MensajeDuplicados(IList<string> duplicados)
        {
            string mensaje = "El maestro contiene códigos de artículo duplicados";
            if (duplicados.Any())
                mensaje += ": " + string.Join(", ", duplicados.Take(MaximoErroresMostrados)) +
                           (duplicados.Count > MaximoErroresMostrados ? $" (y {duplicados.Count - MaximoErroresMostrados} más)" : "");
            return mensaje + ". No se ha importado nada; el maestro anterior se mantiene.";
        }

        private static ValidacionMaestro Fallo(string mensaje, IList<string> errores = null, int totalErrores = 0)
        {
            return new ValidacionMaestro(new ArticuloMaestro[0], new string[0],
                new List<string>(errores ?? new string[0]).AsReadOnly(), totalErrores, mensaje);
        }

        // Una hoja tiene datos si alguna fila tiene alguna celda no vacía (en cualquier columna).
        private static bool TieneDatos(DataTable hoja)
        {
            if (hoja.Columns.Count == 0) return false;
            foreach (DataRow fila in hoja.Rows)
                foreach (object v in fila.ItemArray)
                    if (!EstaVacio(v)) return true;
            return false;
        }

        // Columnas cuya cabecera (sin espacios en los extremos y sin distinguir mayúsculas) es uno de los nombres.
        // Se usa Caption: ExcelDataReader guarda ahí el texto original de la cabecera (el ColumnName lleva un sufijo
        // si se repite).
        private static List<DataColumn> Columnas(DataTable hoja, params string[] nombres)
        {
            return hoja.Columns.Cast<DataColumn>()
                .Where(c => nombres.Any(n => string.Equals((c.Caption ?? c.ColumnName).Trim(), n, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        private static bool EstaVacio(object v)
        {
            return v == null || v is DBNull || (v is string s && s.Trim().Length == 0);
        }

        // Error de la fila (el primero) o null con el artículo.
        private static string Analizar(string hoja, int numero, object valorCodigo, object valorDescripcion, object valorPeso,
                                       out ArticuloMaestro articulo, out bool redondeado)
        {
            articulo = null;
            redondeado = false;
            string prefijo = "Hoja «" + hoja + "», fila " + numero + ": ";

            string codigo = Texto(valorCodigo);
            if (codigo.Length == 0) return prefijo + "el código está vacío.";
            if (codigo.Length > LongitudMaximaCodigo) return prefijo + "el código supera los " + LongitudMaximaCodigo + " caracteres.";

            string descripcion = Texto(valorDescripcion);
            if (descripcion.Length == 0) return prefijo + "la descripción está vacía.";
            if (descripcion.Length > LongitudMaximaDescripcion) return prefijo + "la descripción supera los " + LongitudMaximaDescripcion + " caracteres.";

            if (EstaVacio(valorPeso)) return prefijo + "el peso está vacío.";
            double peso;
            if (!Numero(valorPeso, out peso)) return prefijo + "el peso «" + Recortar(Texto(valorPeso)) + "» no es un número.";
            if (peso < 0) return prefijo + "el peso no puede ser negativo.";
            double entero = Math.Round(peso, MidpointRounding.AwayFromZero);
            if (entero > int.MaxValue) return prefijo + "el peso «" + Recortar(Texto(valorPeso)) + "» es demasiado grande.";

            redondeado = entero != peso;
            articulo = new ArticuloMaestro { Hoja = hoja, Fila = numero, Codigo = codigo, Descripcion = descripcion, Peso = (int)entero };
            return null;
        }

        // Texto de una celda sin los espacios de los extremos. Un número entero se escribe sin decimales (2 -> "2");
        // el resto como hasta ahora (con la cultura del servidor: 2,5 -> "2,5"; 1E+20).
        private static string Texto(object v)
        {
            if (v == null || v is DBNull) return "";
            if (v is string s) return s.Trim();
            if (v is double || v is float || v is decimal)
            {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (Math.Floor(d) == d && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
            }
            return (Convert.ToString(v, CultureInfo.CurrentCulture) ?? "").Trim();
        }

        // Celda numérica, o texto con un número entero o con punto decimal (invariante).
        private static bool Numero(object v, out double numero)
        {
            numero = 0;
            if (v is double || v is float || v is decimal || v is int || v is long || v is short || v is byte)
            {
                numero = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                return !double.IsNaN(numero) && !double.IsInfinity(numero);
            }
            var s = v as string;
            if (s == null) return false;
            s = s.Trim();
            return PatronNumero.IsMatch(s) && double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out numero);
        }

        // Valor a mostrar en un mensaje: acotado para que un valor enorme no desborde el estado.
        private static string Recortar(string valor)
        {
            return valor.Length <= LongitudMaximaValorEnMensaje ? valor : valor.Substring(0, LongitudMaximaValorEnMensaje) + "…";
        }
    }
}
