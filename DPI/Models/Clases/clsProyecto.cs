using System.ComponentModel.DataAnnotations;

namespace DPI
{
    // Validaciones y textos de Proyecto sin tocar la clase generada por T4 (mismo patrón que clsqRowData).
    [MetadataType(typeof(clsProyecto))]
    public partial class Proyecto
    {
        // Valores por defecto de un proyecto nuevo (los mismos que Dimodu.Proyecto y DiAlma.ProyectoAlmacenViewModel).
        public const string NombrePorDefecto = "Proyecto 1";
        public const string ClientePorDefecto = "Cliente 1";
        public const string ElaboradoPorDefecto = "Proyectista 1";
        public const string AprobadoPorDefecto = "Jefe de Dpto 1";

        // Proyecto con los valores por defecto, para mostrar en el formulario de "Nuevo proyecto".
        public static Proyecto NuevoConValoresPorDefecto()
        {
            return new Proyecto
            {
                nombre = NombrePorDefecto,
                cliente = ClientePorDefecto,
                elaborado = ElaboradoPorDefecto,
                aprobado = AprobadoPorDefecto
            };
        }

        private class clsProyecto
        {
            [Display(Name = "Nombre")]
            [Required(ErrorMessage = "El nombre es obligatorio")]
            [StringLength(50, ErrorMessage = "El nombre admite como máximo 50 caracteres")]
            public string nombre { get; set; }

            [Display(Name = "Cliente")]
            [Required(ErrorMessage = "El cliente es obligatorio")]
            [StringLength(50, ErrorMessage = "El cliente admite como máximo 50 caracteres")]
            public string cliente { get; set; }

            [Display(Name = "Elaborado por")]
            [StringLength(50, ErrorMessage = "Elaborado por admite como máximo 50 caracteres")]
            public string elaborado { get; set; }

            [Display(Name = "Aprobado por")]
            [StringLength(50, ErrorMessage = "Aprobado por admite como máximo 50 caracteres")]
            public string aprobado { get; set; }

            [Display(Name = "Fecha")]
            [DisplayFormat(DataFormatString = "{0:dd/MM/yyyy}")]
            public System.DateTime fecha { get; set; }
        }
    }
}
