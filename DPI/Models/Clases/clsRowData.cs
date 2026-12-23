using System;

using System.ComponentModel.DataAnnotations;

namespace DPI.Models.Clases
{
    [MetadataType(typeof(clsRowData))]
    public partial class RowData
    {


        private class clsRowData
        {
            [DisplayFormat(DataFormatString = "{0:dd/MM/yyyy}", ApplyFormatInEditMode = true)]
            public DateTime fecha { get; set; }

        }
    }

    


}