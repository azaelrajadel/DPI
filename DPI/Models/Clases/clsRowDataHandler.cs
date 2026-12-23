using DPI.ViewModel;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Linq;
using System.Web;

namespace DPI.Models.Clases
{
    public static class RowDataHandler
    {
        
        private static int[,] ObtenerMatrizProductosRelacionados(List<Articulo> articulos, List<CalcIncidenciaConjunta> incidencias)
        {
            Dictionary<int, int> productoIndice = new Dictionary<int, int>();
            int size = articulos.Count;
            int[,] matrizProductos = new int[size, size];

            // Crear el diccionario de índices
            for (int i = 0; i < articulos.Count; i++)
            {
                productoIndice[articulos[i].id] = i;
            }

            // Llenar la matriz con los valores de cantidad
            foreach (var incidencia in incidencias)
            {
                if (productoIndice.TryGetValue(incidencia.idArticuloA, out int indexA) &&
                    productoIndice.TryGetValue(incidencia.idArticuloB, out int indexB))
                {
                    matrizProductos[indexA, indexB] = incidencia.cantidad;
                    matrizProductos[indexB, indexA] = incidencia.cantidad; // Asumiendo simetría
                }
            }

            return matrizProductos;
        }

        public static List<vRowData> RowsToRender(List<Articulo> articulos, List<CalcIncidenciaConjunta> incidencias, int startIndex, int count)
        {
            try
            {
                int[,] pedidos = ObtenerMatrizProductosRelacionados(articulos, incidencias);

                var rowsToRender = new List<vRowData>();
                for (int i = startIndex; i < Math.Min(startIndex + count, pedidos.GetLength(0)); i++)
                {
                    var rowData = new int[pedidos.GetLength(1)];
                    for (int j = 0; j < pedidos.GetLength(1); j++)
                    {
                        rowData[j] = pedidos[i, j];
                    }
                    rowsToRender.Add(new vRowData { Index = i, Data = rowData });
                }

                return rowsToRender;
            }
            catch (OutOfMemoryException e)
            {
                throw; // Propagar la excepción para que sea manejada en el controlador
            }
        }

    }
}