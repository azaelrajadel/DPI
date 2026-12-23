using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace DPI.ViewModel
{
    public class MatrizCoincidencia
    {
        //public int[,] Datos { get; set; }
        public List<string> Columnas { get; set; }
        public int valorRelFuerte { get; set; }
        public double indPorcentual { get; set; }
    }

    public class vRows
    {
        public int cantidadTotal { get; set; }
        public List<qRowData> data { get; set; }
    }

    public class vArticulo
    {
        public int cantidadTotal { get; set; }
        public List<qArticulo> data { get; set; }
    }

    public class vRowData
    {
        public int Index { get; set; }
        public int[] Data { get; set; }
    }

    public class TableRowsViewModel
    {
        public IEnumerable<dynamic> Rows { get; set; }
        public List<string> Columnas { get; set; }
        public int ValorRelFuerte { get; set; }
    }

    public class vResRowData
    {
        public IEnumerable<IndicadoresTop20> top20Indices { get; set; }
        public IEnumerable<IndicadoresRelMixtas> relacionesMixtas { get; set; }
        public int valorRelFuerte { get; set; }
        public double indPorcentual { get; set; }

    }

    public class vResUbicacion
    {
        public IEnumerable<Articulo> articulos { get; set; }
        public IEnumerable<IndicadoresRelMixtas> relacionesMixtas { get; set; }
        public int maxCantidad { get; set; }
        public int minCantidad { get; set; }
        public int avgCantidad { get; set; }
        public int cantRefA { get; set; }
    }
}