using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DPI.Models.Clases
{
    public abstract class ImportService : BackgroundProcessBase<ImportStatus>
    {
        // Proyecto de la importación: cada servicio lo pasa a SQL/SP (una instancia por proyecto, ver GestorProcesos).
        public int IdProyecto { get; }

        protected ImportService(int idProyecto)
        {
            IdProyecto = idProyecto;
        }

        protected static string CadenaConexion => ConfigurationManager.ConnectionStrings["DPI"].ConnectionString;

        /// <summary>
        /// Pone a 0 el marcador de "actualización completada" del proyecto (Proyecto.actualizacionCompleta): tras
        /// reimportar hay que volver a Actualizar. Dentro de la transacción de la importación y justo antes de
        /// confirmarla (bloqueo de la fila de Proyecto lo más breve posible: el filtro de proyecto activo la lee en
        /// cada petición, incluidos los sondeos de la propia importación).
        /// </summary>
        protected void InvalidarActualizacion(SqlConnection connection, SqlTransaction transaction)
        {
            using (var command = new SqlCommand("UPDATE dbo.Proyecto SET actualizacionCompleta = 0 WHERE idProyecto = @idProyecto", connection, transaction))
            {
                command.Parameters.AddWithValue("@idProyecto", IdProyecto);
                command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Borra los datos calculados del proyecto (Pedido, CalcIncidenciaConjunta, IndicadoresRelMixtas,
        /// IndicadoresTop20), siempre acotados por idProyecto. Se ejecuta dentro de la transacción recibida.
        /// </summary>
        protected void BorrarCalculados(SqlConnection connection, SqlTransaction transaction)
        {
            using (var command = new SqlCommand(@"
                DELETE FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @idProyecto;
                DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @idProyecto;
                DELETE FROM dbo.IndicadoresTop20 WHERE idProyecto = @idProyecto;
                DELETE FROM dbo.Pedido WHERE idProyecto = @idProyecto;", connection, transaction))
            {
                command.CommandTimeout = 0;
                command.Parameters.AddWithValue("@idProyecto", IdProyecto);
                command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Mensaje para el usuario de un error inesperado de la importación (BD, conexión...): texto fijo + el mensaje
        /// de la excepción en una sola línea y como mucho 200 caracteres (el detalle completo va a la traza).
        /// </summary>
        protected internal static string MensajeErrorInesperado(Exception ex)
        {
            string detalle = System.Text.RegularExpressions.Regex.Replace(ex.Message ?? "", @"\s+", " ").Trim();
            if (detalle.Length > 200) detalle = detalle.Substring(0, 200) + "…";
            return ("Se ha producido un error durante la importación. " + detalle).TrimEnd();
        }

        protected override void InitializeStatus(string processId)
        {
            CurrentStatus = new ImportStatus
            {
                Id = processId,
                Status = "Iniciando",
                Progress = 0
            };
        }

        protected override void UpdateStatus(string status, int progress)
        {
            CurrentStatus.Status = status;
            CurrentStatus.Progress = progress;
        }

        protected override int CurrentProgress()
        {
            return CurrentStatus.Progress;
        }

        protected override bool IsCurrentProcess(string id)
        {
            return CurrentStatus?.Id == id;
        }

        public ImportStatus GetImportStatus(string id)
        {
            if (IsCurrentProcess(id))
            {
                return CurrentStatus;
            }
            else
            {
                return null; // O un estado por defecto si no se encuentra el proceso
            }
        }

        
        protected override void OnProcessStopped()
        {
            
            // Limpiar el estado actual
            //CurrentStatus = null;

        }




    }

    public class ImportStatus
    {
        public string Id { get; set; }
        public string Status { get; set; }
        public int Progress { get; set; }
        public int TotalLineas { get; set; }
        // Avisos para el usuario al terminar con "Completado" (p. ej. pesos redondeados); se muestran como texto.
        public string[] Avisos { get; set; } = new string[0];
    }




}
