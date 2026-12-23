using DPI.DAL.Repositorios;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Linq;
using System.Web;

namespace DPI.Models.Clases
{
    // Tiene su propia unidad de trabajo del proyecto, que se libera con Dispose (usar con using).
    public class RelacionAnalyzer : IDisposable
    {
        public UnidadTrabajoDPI Db { get; }


        //private int[,] relaciones;
        private List<Articulo> articulos;
        public int valorUmbral { get; set; }
        public List<CalcIncidenciaConjunta> relacionesFuertes { get; set; }

        public RelacionAnalyzer(List<Articulo> articulos, double umbralPercentil, int idProyecto)
        {
            Db = new UnidadTrabajoDPI(idProyecto);
            //this.relaciones = relaciones;
            this.articulos = articulos;
            this.relacionesFuertes = this.ObtenerRelacionesFuertes(umbralPercentil);
        }

        private int ValorRelacionFuerte(double umbralPercentil)
        {
            int listaTotal = (int)Math.Pow(articulos.Count, 2);
            int posLista = (int)Math.Floor(listaTotal * (100 - umbralPercentil) / 100);
            List<CalcIncidenciaConjunta> relaciones = Db.CalcIncidenciaConjuntaRepository.Get().OrderByDescending(x => x.cantidad).ToList();
            // Sin relaciones (proyecto sin "Actualizar"), umbral 0 (antes ElementAt(0) sobre una lista vacía lanzaba).
            return relaciones.Count > 0 && relaciones.Count >= posLista ? relaciones.ElementAt(posLista / 2).cantidad : 0;

        }

        public List<CalcIncidenciaConjunta> ObtenerRelacionesFuertes(double umbralPercentil)
        {
            
            valorUmbral = this.ValorRelacionFuerte(umbralPercentil);
            relacionesFuertes = Db.CalcIncidenciaConjuntaRepository.Get().Where(x => x.cantidad >= valorUmbral).ToList();
            return relacionesFuertes;

        }

        public List<int> ObtenerTop20PorcientoABC_ID(decimal peso1, decimal peso2, decimal peso3)
        {
            //TODO: el criterio de ordenamiento es el mismo de la función ventas, líneas, peso
            int cantidadTop20 = (int)(articulos.Count * 0.2);
            //return articulos.OrderByDescending(a => a.ventas)
            //                .Take(cantidadTop20)
            //                .Select(a => a.id)  
            //                .ToList();
            return articulos.OrderByDescending(a => a.PuntuacionABC(peso1, peso2, peso3))
                            .Take(cantidadTop20)
                            .Select(a => a.id)
                            .ToList();
        }

        public List<(string descripcion, int ventas)> ObtenerTop20PorcientoABC_Nombres(decimal peso1, decimal peso2, decimal peso3)
        {
            int cantidadTop20 = (int)(articulos.Count * 0.2);

            //return articulos.OrderByDescending(a => a.ventas)
            //    .Take(cantidadTop20)
            //    .Select(a => (a.descripcion, a.ventas))
            //    .ToList();
            return articulos.OrderByDescending(a => a.PuntuacionABC(peso1, peso2, peso3))
                            .Take(cantidadTop20)
                            .Select(a => (a.descripcion, a.ventas))
                            .ToList();
        }


        public IEnumerable<IndicadoresRelMixtas> ObtenerRelacionesMixtas(decimal peso1, decimal peso2, decimal peso3)
        {
            List<int> top20Indices = this.ObtenerTop20PorcientoABC_ID(peso1, peso2, peso3);

            // Crear un diccionario para buscar los nombres de los artículos por su ID
            var articuloDictionary = articulos.ToDictionary(a => a.id, a => a.descripcion);

            return relacionesFuertes
                .Where(r => top20Indices.Contains(r.idArticuloA) ^ top20Indices.Contains(r.idArticuloB)) // Usar XOR (^)
                .Select(r =>
                {
                    bool aInTop20 = top20Indices.Contains(r.idArticuloA);
                    string descA = articuloDictionary.TryGetValue(r.idArticuloA, out var dA) ? dA : "ID no encontrado";
                    string descB = articuloDictionary.TryGetValue(r.idArticuloB, out var dB) ? dB : "ID no encontrado";

                    return aInTop20
                        ? new IndicadoresRelMixtas
                        {
                            idArticuloA = r.idArticuloA,
                            descripcionA = descA,
                            idArticuloB = r.idArticuloB,
                            descripcionB = descB,
                            cantidad = r.cantidad,
                            distancia = 0
                        }
                        : new IndicadoresRelMixtas
                        {
                            idArticuloA = r.idArticuloB,
                            descripcionA = descB,
                            idArticuloB = r.idArticuloA,
                            descripcionB = descA,
                            cantidad = r.cantidad,
                            distancia = 0
                        };
                });
                //.ToList();
        }

        public void Dispose()
        {
            Db.Dispose();
        }



    }

}
