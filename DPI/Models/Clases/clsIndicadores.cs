using DPI.DAL.Repositorios;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Linq;
using System.Web;

namespace DPI.Models.Clases
{
    // Indicadores del proyecto; tiene su propia unidad de trabajo, que se libera con Dispose (usar con using).
    public class Indicadores : IDisposable
    {
        public UnidadTrabajoDPI Db { get; }

        public Indicadores(int idProyecto)
        {
            Db = new UnidadTrabajoDPI(idProyecto);
        }

        public void ActIndicadorTop20()
        {
            using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
            {
                connection.Open();
                using (var command = new SqlCommand("EXEC dbo.sp_IndicadoresTop20 @idProyecto", connection))
                {
                    command.CommandTimeout = 0;
                    command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                    command.ExecuteNonQuery();
                }

            }
        }

        // Borra solo las relaciones mixtas del proyecto (antes TRUNCATE TABLE, que borraba las de todos los proyectos).
        // Por la conexión de la unidad (Db), dentro de la transacción de ActIndicadorRelMixta: si después falla el
        // guardado, el borrado se deshace y el proyecto conserva sus relaciones anteriores.
        private void BorrarRelacionesMixtas()
        {
            Db.Context.Database.ExecuteSqlCommand("DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @p0", Db.IdProyecto);
        }

        public void ActIndicadorRelMixta()
        {
            ActIndicadorRelMixta(Db.ParametrosRepository.Get().FirstOrDefault());
        }

        /// <summary>
        /// Recalcula las relaciones mixtas del proyecto con los parámetros dados, fija su valorRelFuerte y los guarda.
        /// <paramref name="param"/> debe ser la fila de Parametros del proyecto leída (o insertada) con esta misma unidad
        /// (Db); una entidad desconectada solo se acepta si es del proyecto (Update + Save lo comprueban).
        /// </summary>
        public void ActIndicadorRelMixta(Parametros param)
        {
            if (param == null)
                throw new InvalidOperationException("El proyecto no tiene parámetros.");

            List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();

            //analizador de relaciones
            IEnumerable<IndicadoresRelMixtas> ind;
            int valorUmbral;
            using (RelacionAnalyzer analyzer = new RelacionAnalyzer(articulos, (double)param.porCoincidencia, Db.IdProyecto))
            {
                ind = analyzer.ObtenerRelacionesMixtas(param.porVentas, param.porPedidos, param.porPeso).ToList();
                valorUmbral = analyzer.valorUmbral;
            }

            // Todo o nada: borrar las relaciones anteriores, insertar las nuevas y guardar valorRelFuerte en una sola
            // transacción (SaveChanges la usa). Si algo falla, se deshace y basta con volver a ejecutar el paso.
            using (var tx = Db.Context.Database.BeginTransaction())
            {
                BorrarRelacionesMixtas();

                Db.IndicadoresRelMixtasRepository.Insert(ind);

                param.valorRelFuerte = valorUmbral;
                // Entidad ya seguida por esta unidad (leída o insertada aquí): basta el seguimiento de cambios.
                if (Db.Context.Entry(param).State == EntityState.Detached)
                    Db.ParametrosRepository.Update(param);

                Db.Save();
                tx.Commit();
            }
        }

        public void Dispose()
        {
            Db.Dispose();
        }
    }
}
