using System.Configuration;
using System.Data.SqlClient;
using System.Linq;
using DPI.DAL.Repositorios;

namespace DPI.Servicios
{
    // Nivel del menu: 0 sin proyecto; 1 proyecto abierto; 2 con la actualizacion de las tablas completada (los 4 pasos);
    // 3 ademas con ubicaciones.
    public static class MenuProyecto
    {
        public static int Nivel(bool abierto, bool tieneCalculados, bool tieneUbicaciones)
        {
            if (!abierto) return 0;
            if (!tieneCalculados) return 1;
            return tieneUbicaciones ? 3 : 2;
        }

        // Nivel del proyecto de la unidad de trabajo (que esta abierto). "Calculados" = el marcador
        // Proyecto.actualizacionCompleta (lo pone el paso 4 de Actualizar al terminar bien) y relaciones calculadas
        // (CalcIncidenciaConjunta); no se exigen filas en IndicadoresTop20/IndicadoresRelMixtas, que pueden quedar vacias
        // en proyectos pequeños. Las comprobaciones son consultas EXISTS/TOP 1 en el servidor.
        public static int Calcular(UnidadTrabajoDPI db)
        {
            int id = db.IdProyecto;
            bool completa = db.Context.Proyecto.Where(p => p.idProyecto == id).Select(p => p.actualizacionCompleta).FirstOrDefault();
            return Nivel(true,
                completa && db.CalcIncidenciaConjuntaRepository.Consulta().Any(),
                db.ArticuloRepository.Consulta().Any(a => a.ubicacion > 0));
        }

        /// <summary>
        /// Pone el marcador de "actualizacion de las tablas completada" del proyecto: false al empezar cualquier paso de
        /// Actualizar, true solo cuando el paso 4 termina bien. Las importaciones con exito lo ponen a 0 en su propia
        /// transaccion (ImportService.InvalidarActualizacion). Sentencia autonoma y breve (no deja bloqueos).
        /// </summary>
        public static void MarcarActualizacion(int idProyecto, bool completa)
        {
            using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
            using (var command = new SqlCommand("UPDATE dbo.Proyecto SET actualizacionCompleta = @completa WHERE idProyecto = @idProyecto", connection))
            {
                command.Parameters.AddWithValue("@completa", completa);
                command.Parameters.AddWithValue("@idProyecto", idProyecto);
                connection.Open();
                command.ExecuteNonQuery();
            }
        }
    }
}
