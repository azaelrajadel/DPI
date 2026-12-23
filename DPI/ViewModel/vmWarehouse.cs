using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace DPI.ViewModel
{
    public class vmWarehouse
    {
    }

    public class vmComparativaDistancias
    {
        public int DistanciaTotalAG { get; set; }
        public int DistanciaTotalK { get; set; }
        public decimal PromedioAG { get; set; }
        public decimal PromedioK { get; set; }
        public string MetodoOptimo { get; set; }
    }
}