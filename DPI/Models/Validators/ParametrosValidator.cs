using DPI.DAL.Repositorios;
using FluentValidation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Web;

namespace DPI.Models.Validators
{
    public class ParametrosValidator : AbstractValidator<Parametros>
    {
        public ParametrosValidator()
        {
            Reglas();
        }

        
        protected void Regla_Z(Expression<Func<Parametros, int>> propertySelector, string variable, int valor)
        {
            RuleFor(propertySelector).Must(x => x.ToString().Length <= valor.ToString().Length)
                .WithMessage(String.Format("{0}: La cantidad de dígitos tiene que ser menor o igual que {1}", variable, valor.ToString().Length));

            RuleFor(propertySelector).GreaterThan(0)
                        .WithMessage(String.Format("{0}: El valor tiene que ser mayor que {1}", variable, 0));

            RuleFor(propertySelector).LessThanOrEqualTo(valor)
                        .WithMessage(String.Format("{0}: El valor tiene que ser menor o igual que {1}", variable, valor.ToString("N0")));
        }

        protected void Regla_Q(Expression<Func<Parametros, decimal>> propertySelector, string variable, decimal valor)
        {
            RuleFor(propertySelector).GreaterThanOrEqualTo(0)
                        .WithMessage(String.Format("{0}: El valor tiene que ser mayor que {1}", variable, 0));

            RuleFor(propertySelector).LessThanOrEqualTo(valor)
                        .WithMessage(String.Format("{0}: El valor tiene que ser menor o igual que {1}", variable, valor.ToString("N0")));

        }

        protected void Regla_SumatoriaPonderacion()
        {
            RuleFor(x => x.porVentas + x.porPedidos + x.porPeso).LessThanOrEqualTo(1)
                        .WithMessage(String.Format("Sumatoria de Factores de Influencia: El valor tiene que ser menor o igual que 1"));

            
        }

        private void Reglas()
        {
            Regla_Q(x => x.porVentas, "Influencia de las Unidades Picadas", 1m);
            Regla_Q(x => x.porPedidos, "Influencia de las Líneas de Pedido", 1m);
            Regla_Q(x => x.porPeso, "Influencia del Peso", 1m);
            Regla_SumatoriaPonderacion();

            Regla_Q(x => x.porAlmacen, "Parte del Almacén a Evaluar", 100);
            Regla_Q(x => x.porCoincidencia, "Indicador Establecido para Relaciones Fuertes", 100);

            Regla_Z(x => x.nroSimulaciones, "Número de Generaciones", 100_000_000);
            Regla_Z(x => x.nroIndividuos, "Número de Individuos en la Población", 100_000);
            Regla_Z(x => x.corrVentas, "Divisor Corrector de las Ventas", 1000);
            Regla_Z(x => x.corrRelaciones, "Divisor Corrector de las Relaciones", 1000);

        }

    }
}