using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Threading;

namespace DPI.Models.Clases
{
    public class IS_Articulo : ImportService
    {
        // Filas por envío de SqlBulkCopy (y por actualización del progreso de la inserción).
        private const int TamanoLote = 5000;
        // Reparto del progreso: lectura del libro 0-10 %, validación 10-20 %, inserción 20-99 % y 100 al confirmar.
        private const int ProgresoValidacion = 10;
        private const int ProgresoInsercion = 20;
        private const string FaseLectura = "En progreso (leyendo el archivo)";
        private const string FaseValidacion = "En progreso (validando el archivo)";

        // Una instancia por proyecto (antes un singleton único).
        private static readonly GestorProcesos<IS_Articulo> _procesos = new GestorProcesos<IS_Articulo>();

        public static IS_Articulo Para(int idProyecto)
        {
            return _procesos.Para(idProyecto, id => new IS_Articulo(id));
        }

        // Instancia del proyecto si existe, sin crearla (para ProyectoOcupado).
        internal static IS_Articulo Buscar(int idProyecto)
        {
            return _procesos.Buscar(idProyecto);
        }

        // Descarta la instancia del proyecto (al eliminarlo; sin proceso en curso).
        public static void Quitar(int idProyecto)
        {
            _procesos.Quitar(idProyecto);
        }

        private IS_Articulo(int idProyecto) : base(idProyecto) { }

        // Si el fichero no es un libro de Excel termina con "Error: El archivo no es un libro de Excel válido...".
        public string StartImport(byte[] fileBytes)
        {
            return StartProcess(cancellationToken =>
            {
                UpdateStatusSiHay(FaseLectura, 0);
                ImportarDatos(MaestroExcel.LeerExcel(fileBytes), cancellationToken);
            });
        }

        // Igual que StartImport(byte[]) con las hojas ya leídas (columnas CodProd, Descripcion, Peso).
        public string StartImport(DataSet datos)
        {
            return StartProcess(cancellationToken =>
            {
                ImportarDatos(datos, cancellationToken);
            });
        }

        /// <summary>
        /// Sustituye el maestro del proyecto por el de las hojas recibidas, todo o nada:
        /// (1) valida el libro entero sin tocar la BD (MaestroExcel: columnas por nombre en cada hoja, filas, duplicados);
        /// si hay errores lanza InvalidOperationException con el mensaje para el usuario y no cambia nada;
        /// (2) en UNA transacción borra los calculados del proyecto y sus artículos e inserta los nuevos con SqlBulkCopy.
        /// Cualquier error o cancelación deshace la transacción y el maestro anterior queda intacto. RowData y
        /// Parametros se conservan. Con un proceso en curso deja en el estado TotalLineas y los avisos (pesos
        /// redondeados o 0). Devuelve el número de artículos importados.
        /// </summary>
        public int ImportarDatos(DataSet datos, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            UpdateStatusSiHay(FaseValidacion, ProgresoValidacion);
            ValidacionMaestro validacion = MaestroExcel.Validar(datos, (revisadas, total) =>
                UpdateStatusSiHay(FaseValidacion, Math.Min(ProgresoInsercion - 1,
                    ProgresoValidacion + (int)((long)revisadas * (ProgresoInsercion - ProgresoValidacion) / Math.Max(1, total)))));
            if (!validacion.Correcta)
                throw new InvalidOperationException(validacion.MensajeError);

            int insertados = Insertar(validacion.Articulos, cancellationToken);

            if (CurrentStatus != null)
            {
                CurrentStatus.TotalLineas = insertados;
                CurrentStatus.Avisos = validacion.Avisos.ToArray();
            }
            UpdateStatusSiHay("Completado", 100);
            return insertados;
        }

        // Una transacción: borrado de calculados y maestro del proyecto + inserción por lotes. Devuelve las filas insertadas.
        private int Insertar(IReadOnlyList<ArticuloMaestro> articulos, CancellationToken cancellationToken)
        {
            try
            {
                using (var connection = new SqlConnection(CadenaConexion))
                {
                    connection.Open();
                    using (var transaction = connection.BeginTransaction())
                    {
                        BorrarCalculados(connection, transaction);
                        using (var command = new SqlCommand("DELETE FROM dbo.Articulo WHERE idProyecto = @idProyecto", connection, transaction))
                        {
                            command.CommandTimeout = 0;
                            command.Parameters.AddWithValue("@idProyecto", IdProyecto);
                            command.ExecuteNonQuery();
                        }
                        ProgresoImportando(ProgresoInsercion);

                        int insertados = 0;
                        using (DataTable lote = NuevoLote())
                        {
                            foreach (ArticuloMaestro a in articulos)
                            {
                                lote.Rows.Add(a.Codigo, a.Descripcion, a.Peso, IdProyecto);
                                if (lote.Rows.Count == TamanoLote)
                                    insertados += Enviar(connection, transaction, lote, insertados, articulos.Count, cancellationToken);
                            }
                            if (lote.Rows.Count > 0)
                                insertados += Enviar(connection, transaction, lote, insertados, articulos.Count, cancellationToken);
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                        InvalidarActualizacion(connection, transaction);
                        transaction.Commit();
                        return insertados;
                    }
                }
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                // La cancelación de la copia puede llegar como SqlException/InvalidOperationException: se notifica como cancelada.
                throw new OperationCanceledException(cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 2601 || ex.Number == 2627)
            {
                // Red de seguridad del índice único (idProyecto, codigo) si la BD compara distinto que la validación.
                throw new InvalidOperationException(MaestroExcel.MensajeDuplicados(MaestroExcel.Duplicados(articulos.Select(a => a.Codigo))), ex);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Importación del maestro del proyecto {0}: {1}", IdProyecto, ex);
                throw new InvalidOperationException(MensajeErrorInesperado(ex), ex);
            }
        }

        // Tabla propia con las columnas de destino (el mapeo es por nombre, nunca por posición).
        private static DataTable NuevoLote()
        {
            var lote = new DataTable();
            lote.Columns.Add("codigo", typeof(string));
            lote.Columns.Add("descripcion", typeof(string));
            lote.Columns.Add("peso", typeof(int));
            lote.Columns.Add("idProyecto", typeof(int));
            return lote;
        }

        // Inserta el lote (y lo vacía) dentro de la transacción con un SqlBulkCopy nuevo; informa del progreso 20-99 %.
        private int Enviar(SqlConnection connection, SqlTransaction transaction, DataTable lote, int insertadosAntes, int total, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // CheckConstraints: la FK FK_Articulo_Proyecto se comprueba y sigue siendo de confianza (is_not_trusted = 0).
            // Sin TableLock: la tabla es compartida por todos los proyectos.
            using (var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction))
            {
                bulkCopy.DestinationTableName = "dbo.Articulo";
                bulkCopy.BulkCopyTimeout = 0;
                foreach (DataColumn columna in lote.Columns)
                    bulkCopy.ColumnMappings.Add(columna.ColumnName, columna.ColumnName);
                // Cancelable: "Detener" no espera al final del lote (la transacción se deshace).
                bulkCopy.WriteToServerAsync(lote, cancellationToken).GetAwaiter().GetResult();
            }
            int enviadas = lote.Rows.Count;
            lote.Clear();
            int hechas = insertadosAntes + enviadas;
            ProgresoImportando(Math.Min(99, ProgresoInsercion + (int)((long)hechas * (99 - ProgresoInsercion) / Math.Max(1, total))));
            TrasLote?.Invoke((hechas + TamanoLote - 1) / TamanoLote, cancellationToken);
            return enviadas;
        }

        /// <summary>
        /// Solo para pruebas (null en producción): se llama tras insertar cada lote, dentro de la transacción, con el
        /// número de lote (1, 2...) y el token de la importación. Permite cancelar en un punto exacto de la inserción.
        /// </summary>
        internal Action<int, CancellationToken> TrasLote { get; set; }

        /// <summary>
        /// Solo para pruebas (null en producción): se llama tras cada cambio del estado (texto y progreso), en el hilo
        /// de la importación. Permite comprobar las fases y el progreso sin depender del tiempo.
        /// </summary>
        internal Action<string, int> AlActualizarEstado { get; set; }

        protected override void UpdateStatus(string status, int progress)
        {
            base.UpdateStatus(status, progress);
            AlActualizarEstado?.Invoke(status, progress);
        }

        // Mismo formato que la importación de RowData.
        private void ProgresoImportando(int progreso)
        {
            UpdateStatusSiHay($"En progreso (importando): {progreso}% completado", progreso);
        }

        // ImportarDatos también se usa fuera de un proceso en segundo plano (sin estado).
        private void UpdateStatusSiHay(string status, int progress)
        {
            if (CurrentStatus != null) UpdateStatus(status, progress);
        }
    }
}
