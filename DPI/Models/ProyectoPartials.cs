namespace DPI
{
    // Las clases generadas por T4 (Model1.tt) ya declaran la propiedad idProyecto;
    // aquí solo se añade la interfaz para poder filtrar por proyecto de forma genérica.
    public partial class Articulo : IDeProyecto { }
    public partial class Pedido : IDeProyecto { }
    public partial class RowData : IDeProyecto { }
    public partial class Parametros : IDeProyecto { }
    public partial class CalcIncidenciaConjunta : IDeProyecto { }
    public partial class IndicadoresRelMixtas : IDeProyecto { }
    public partial class IndicadoresTop20 : IDeProyecto { }
    public partial class qArticulo : IDeProyecto { }
    public partial class qRowData : IDeProyecto { }
}
