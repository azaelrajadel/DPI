using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Web;

namespace DPI
{
    [MetadataType(typeof(clsqRowData))]
    public partial class qRowData
    {
        private class clsqRowData
        {
            [DisplayFormat(DataFormatString = "{0:dd/MM/yyyy}", ApplyFormatInEditMode = true)]
            public System.DateTime fecha { get; set; }
            [DisplayFormat(DataFormatString = "{0:n0}")]
            public int cantidad { get; set; }
            
        }
    }
}