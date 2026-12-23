using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DPI.Models.Clases
{
    /// <summary>
    /// Ficheros temporales de importación en la carpeta CarpetaVirtual (App_Data: IIS no la sirve como estática): nombre
    /// único por importación (&lt;idProyecto&gt;_&lt;guid&gt;_&lt;nombre saneado&gt;) y borrado siempre al terminar, con
    /// éxito o con error.
    /// </summary>
    public static class ArchivosImportacion
    {
        private const int LongitudMaximaNombre = 100;

        /// <summary>Carpeta (virtual) de los temporales de importación.</summary>
        public const string CarpetaVirtual = "~/App_Data/Importaciones";

        /// <summary>Carpeta (virtual) de los temporales de versiones anteriores: solo se limpia al arrancar.</summary>
        public const string CarpetaVirtualAntigua = "~/Content/Files";

        /// <summary>Crea la carpeta física si no existe y la devuelve.</summary>
        public static string PrepararCarpeta(string carpeta)
        {
            Directory.CreateDirectory(carpeta);
            return carpeta;
        }

        // Ruta única dentro de carpeta. El nombre original solo aporta la parte final, sin separadores, ".." ni caracteres no válidos.
        public static string RutaTemporal(string carpeta, int idProyecto, string nombreOriginal)
        {
            if (string.IsNullOrEmpty(carpeta)) throw new ArgumentNullException(nameof(carpeta));

            string raiz = Path.GetFullPath(carpeta).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string ruta = Path.Combine(raiz, idProyecto + "_" + Guid.NewGuid().ToString("N") + "_" + Sanear(nombreOriginal));

            // Defensa adicional: el resultado tiene que quedar directamente dentro de la carpeta.
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(ruta)), raiz, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Nombre de archivo no válido.");
            return ruta;
        }

        private static string Sanear(string nombreOriginal)
        {
            string nombre = nombreOriginal ?? "";
            int corte = nombre.LastIndexOfAny(new[] { '\\', '/' });
            if (corte >= 0) nombre = nombre.Substring(corte + 1);

            var invalidos = Path.GetInvalidFileNameChars();
            nombre = new string(nombre.Select(c => invalidos.Contains(c) ? '_' : c).ToArray());
            while (nombre.Contains("..")) nombre = nombre.Replace("..", ".");
            nombre = nombre.Trim(' ', '.');

            if (nombre.Length > LongitudMaximaNombre)
            {
                string ext = Path.GetExtension(nombre);
                if (ext.Length > 10) ext = "";
                nombre = nombre.Substring(0, LongitudMaximaNombre - ext.Length) + ext;
            }
            return nombre.Length == 0 ? "archivo" : nombre;
        }

        // Borra el fichero si existe. No lanza (se usa en finally y no debe tapar el error de la importación).
        public static void Eliminar(string ruta)
        {
            if (string.IsNullOrEmpty(ruta)) return;
            try
            {
                if (File.Exists(ruta)) File.Delete(ruta);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Trace.TraceWarning("No se pudo eliminar el archivo temporal {0}: {1}", ruta, e.Message);
            }
        }

        // Nombre generado por RutaTemporal: <idProyecto>_<guid "N">_...
        private static readonly Regex PatronTemporal = new Regex(@"^\d+_[0-9a-f]{32}_", RegexOptions.CultureInvariant);

        /// <summary>
        /// Borra de la carpeta los temporales de importación (patrón de RutaTemporal) con más de la antigüedad indicada:
        /// los que quedan si el reciclado del pool interrumpe una importación. Best-effort: nunca lanza.
        /// </summary>
        public static void LimpiarHuerfanos(string carpeta, TimeSpan antiguedad)
        {
            try
            {
                if (string.IsNullOrEmpty(carpeta) || !Directory.Exists(carpeta)) return;
                DateTime limite = DateTime.UtcNow - antiguedad;
                foreach (string ruta in Directory.GetFiles(carpeta))
                {
                    try
                    {
                        if (PatronTemporal.IsMatch(Path.GetFileName(ruta)) && File.GetLastWriteTimeUtc(ruta) < limite)
                            Eliminar(ruta);
                    }
                    catch (Exception e)
                    {
                        Trace.TraceWarning("No se pudo revisar el archivo temporal {0}: {1}", ruta, e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Trace.TraceWarning("No se pudo limpiar la carpeta de temporales {0}: {1}", carpeta, e.Message);
            }
        }

        // Ejecuta la acción con la ruta y elimina el fichero al terminar, aunque la acción lance.
        public static void Usar(string ruta, Action<string> accion)
        {
            try
            {
                accion(ruta);
            }
            finally
            {
                Eliminar(ruta);
            }
        }
    }
}
