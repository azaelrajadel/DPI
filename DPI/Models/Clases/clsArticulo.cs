using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Web;

namespace DPI
{
    [MetadataType(typeof(clsArticulo))]
    public partial class Articulo
    {
        public decimal ordenNormalizada { get; set; }
        public decimal ventaNormalizada { get; set; }
        public decimal pesoNormalizado { get; set; }


        //public void VentaNormalizada(int max)
        //{
        //    ventaNormalizada =  (decimal)this.ventas / max;
        //}

        //public void OrdenNormalizada(int max)
        //{
        //    ordenNormalizada = (decimal)this.ordenes / max;
        //}

        //public void PesoNormalizado(int max)
        //{
        //    pesoNormalizado = (decimal)this.peso / max;
        //}

        //public void Normalizar(int maxVentas, int maxOrdenes, int maxPeso)
        //{
        //    this.VentaNormalizada(maxVentas);
        //    this.OrdenNormalizada(maxOrdenes);
        //    this.PesoNormalizado(maxPeso);
        //}

        public decimal PuntuacionABC(decimal peso1, decimal peso2, decimal peso3)
        {
            return peso1 * ventas + peso2 * ordenes + peso3 * peso;
        }

        private class clsArticulo
        {
            [DisplayFormat(DataFormatString = "{0:n0}")]
            public int peso { get; set; }
            [DisplayFormat(DataFormatString = "{0:n0}")]
            public int ventas { get; set; }
            [DisplayFormat(DataFormatString = "{0:n0}")]
            public int ordenes { get; set; }

        }
    }
}