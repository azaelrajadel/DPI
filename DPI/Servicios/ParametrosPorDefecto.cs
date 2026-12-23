namespace DPI.Servicios
{
    // Parametros iniciales de un proyecto nuevo (una fila de Parametros por proyecto).
    public static class ParametrosPorDefecto
    {
        public static Parametros Crear(int idProyecto)
        {
            return new Parametros
            {
                idProyecto = idProyecto,
                porVentas = 0.40m,
                porPedidos = 0.60m,
                porPeso = 0.00m,
                porCoincidencia = 99.70m,
                nroSimulaciones = 1000000,
                nroIndividuos = 1000,
                porAlmacen = 100.00m,
                valorRelFuerte = 63,
                corrVentas = 30,
                corrRelaciones = 100,
                incluirSolInicial = true
            };
        }
    }
}
