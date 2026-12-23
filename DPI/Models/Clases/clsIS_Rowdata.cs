using System;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace DPI.Models.Clases
{
    public class IS_RowData : ImportService
    {
        // Filas por envío de SqlBulkCopy (y por actualización del progreso de la inserción).
        private const int TamanoLote = 5000;
        // Reparto del progreso: validación 0-40 %, inserción 40-100 %.
        private const int ProgresoValidacion = 40;

        // Una instancia por proyecto (antes un singleton único).
        private static readonly GestorProcesos<IS_RowData> _procesos = new GestorProcesos<IS_RowData>();

        public static IS_RowData Para(int idProyecto)
        {
            return _procesos.Para(idProyecto, id => new IS_RowData(id));
        }

        // Instancia del proyecto si existe, sin crearla (para ProyectoOcupado).
        internal static IS_RowData Buscar(int idProyecto)
        {
            return _procesos.Buscar(idProyecto);
        }

        // Descarta la instancia del proyecto (al eliminarlo; sin proceso en curso).
        public static void Quitar(int idProyecto)
        {
            _procesos.Quitar(idProyecto);
        }

        private IS_RowData(int idProyecto) : base(idProyecto) { }

        /// <summary>
        /// Importa el CSV en el RowData del proyecto en segundo plano, todo o nada:
        /// (1) valida el fichero entero sin tocar la BD (RowDataCsv); si hay errores termina con "Error: ..." y no cambia nada;
        /// (2) en UNA transacción borra los calculados (Pedido, CalcIncidenciaConjunta e indicadores) y el RowData del
        /// proyecto e inserta todas las filas con SqlBulkCopy; cualquier error o cancelación deshace la transacción.
        /// El servicio se queda con el fichero: lo elimina siempre al terminar (con éxito, error o cancelación),
        /// y también si la importación no llega a arrancar (devuelve null o lanza).
        /// </summary>
        public string StartImport(string rutaArchivo)
        {
            string id = null;
            try
            {
                id = StartProcess(cancellationToken =>
                {
                    ArchivosImportacion.Usar(rutaArchivo, ruta => Importar(ruta, cancellationToken));
                });
                return id;
            }
            finally
            {
                if (id == null) ArchivosImportacion.Eliminar(rutaArchivo);
            }
        }

        private void Importar(string rutaArchivo, CancellationToken cancellationToken)
        {
            using (var flujo = new FileStream(rutaArchivo, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
            {
                ValidacionRowData validacion = RowDataCsv.Validar(flujo, cancellationToken,
                    p => Progreso("validando el archivo", p * ProgresoValidacion / 100));
                if (!validacion.Correcta)
                    throw new InvalidDataException(validacion.MensajeError);

                int insertadas = Insertar(flujo, validacion.FilasValidas, cancellationToken);
                CurrentStatus.TotalLineas = insertadas;
            }
        }

        private void Progreso(string fase, int progreso)
        {
            UpdateStatus($"En progreso ({fase}): {progreso}% completado", progreso);
        }

        // Pasada 2: una transacción (borrado + inserción). Devuelve las filas insertadas.
        private int Insertar(Stream flujo, int totalFilas, CancellationToken cancellationToken)
        {
            Progreso("importando", ProgresoValidacion);
            try
            {
                return InsertarEnTransaccion(flujo, totalFilas, cancellationToken);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is InvalidDataException))
            {
                // Error inesperado (BD, conexión...): mensaje de usuario de una línea; el detalle, a la traza.
                Trace.TraceError("Importación de RowData del proyecto {0}: {1}", IdProyecto, ex);
                throw new InvalidOperationException(MensajeErrorInesperado(ex), ex);
            }
        }

        private int InsertarEnTransaccion(Stream flujo, int totalFilas, CancellationToken cancellationToken)
        {
            using (var connection = new SqlConnection(CadenaConexion))
            {
                connection.Open();
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        BorrarCalculados(connection, transaction);
                        using (var command = new SqlCommand(@"
                            DELETE FROM dbo.RowData WHERE idProyecto = @idProyecto;
                            -- Las ventas, órdenes y ubicaciones salían del RowData anterior: se reinician (el menú vuelve
                            -- a nivel 1 y hay que volver a Actualizar y Ubicar).
                            UPDATE dbo.Articulo SET ventas = 0, ordenes = 0, ubicacion = 0 WHERE idProyecto = @idProyecto;", connection, transaction))
                        {
                            command.CommandTimeout = 0;
                            command.Parameters.AddWithValue("@idProyecto", IdProyecto);
                            command.ExecuteNonQuery();
                        }
                        cancellationToken.ThrowIfCancellationRequested();

                        int insertadas = 0;
                        // CheckConstraints: la FK FK_RowData_Proyecto se comprueba y sigue siendo de confianza (is_not_trusted = 0).
                        using (var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction))
                        using (DataTable lote = NuevoLote())
                        {
                            bulkCopy.DestinationTableName = "dbo.RowData";
                            bulkCopy.BatchSize = TamanoLote;
                            bulkCopy.BulkCopyTimeout = 0;
                            foreach (DataColumn columna in lote.Columns)
                                bulkCopy.ColumnMappings.Add(columna.ColumnName, columna.ColumnName);

                            foreach (FilaRowData fila in RowDataCsv.Filas(flujo))
                            {
                                lote.Rows.Add(fila.Fecha, fila.Pedido, fila.CodProd, fila.Cantidad, IdProyecto);
                                if (lote.Rows.Count == TamanoLote)
                                    insertadas += Enviar(bulkCopy, lote, insertadas, totalFilas, cancellationToken);
                            }
                            if (lote.Rows.Count > 0)
                                insertadas += Enviar(bulkCopy, lote, insertadas, totalFilas, cancellationToken);
                        }

                        if (insertadas != totalFilas)
                            throw new InvalidDataException($"El archivo ha cambiado durante la importación ({insertadas} filas leídas de {totalFilas}).");
                        cancellationToken.ThrowIfCancellationRequested();
                        InvalidarActualizacion(connection, transaction);
                        transaction.Commit();
                        return insertadas;
                    }
                    catch (Exception ex)
                    {
                        try { transaction.Rollback(); }
                        catch (Exception) { /* la conexión ya no tiene transacción: SQL Server la ha deshecho */ }
                        if (cancellationToken.IsCancellationRequested && !(ex is OperationCanceledException))
                        {
                            // Se informa como cancelación; la excepción original queda en la traza.
                            Trace.TraceError("Importación de RowData del proyecto {0} cancelada; excepción original: {1}", IdProyecto, ex);
                            throw new OperationCanceledException(cancellationToken);
                        }
                        throw;
                    }
                }
            }
        }

        private static DataTable NuevoLote()
        {
            var lote = new DataTable();
            lote.Columns.Add("fecha", typeof(DateTime));
            lote.Columns.Add("pedido", typeof(string));
            lote.Columns.Add("codProd", typeof(string));
            lote.Columns.Add("cantidad", typeof(int));
            lote.Columns.Add("idProyecto", typeof(int));
            return lote;
        }

        // Inserta el lote (y lo vacía) dentro de la transacción; informa del progreso 40-100 %.
        private int Enviar(SqlBulkCopy bulkCopy, DataTable lote, int insertadasAntes, int totalFilas, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bulkCopy.WriteToServer(lote);
            int enviadas = lote.Rows.Count;
            lote.Clear();
            long hechas = insertadasAntes + enviadas;
            Progreso("importando", ProgresoValidacion + (int)(hechas * (99 - ProgresoValidacion) / Math.Max(1, totalFilas)));
            TrasLote?.Invoke((int)((hechas + TamanoLote - 1) / TamanoLote), cancellationToken);
            return enviadas;
        }

        /// <summary>
        /// Solo para pruebas (null en producción): se llama tras insertar cada lote, dentro de la transacción, con el
        /// número de lote (1, 2...) y el token de la importación. Permite cancelar en un punto exacto de la inserción.
        /// </summary>
        internal Action<int, CancellationToken> TrasLote { get; set; }
    }
}
