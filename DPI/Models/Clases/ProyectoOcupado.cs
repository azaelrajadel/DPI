using DPI.Models.Clases;

namespace DPI
{
    // Indica si un proyecto tiene un proceso en curso: optimización, importación del maestro o de RowData.
    // Con proceso en curso se rechazan eliminar, copiar y reimportar el proyecto.
    // (La actualización de tablas no es un proceso con estado: son peticiones síncronas sin registro en memoria.)
    public static class ProyectoOcupado
    {
        public static bool Hay(int idProyecto)
        {
            return EnCurso(GeneticAlgorithmService.Buscar(idProyecto))
                || EnCurso(IS_Articulo.Buscar(idProyecto))
                || EnCurso(IS_RowData.Buscar(idProyecto));
        }

        private static bool EnCurso<T>(BackgroundProcessBase<T> proceso)
        {
            return proceso != null && proceso.EnCurso;
        }
    }
}
