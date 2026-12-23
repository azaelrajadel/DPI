using DPI.DAL.Repositorios;
using DPI.Filters;
using DPI.Servicios;
using DPI.Models.Clases;
using DPI.Models.Validators;
using FluentValidation.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace DPI.Controllers
{
    [Authorize]
    [ProyectoActivo]
    [ValidarAntiForgeryTokenAjax]
    public class ParametrosController : Controller
    {
        // Mensaje al usuario si falla el guardado por un error inesperado (el detalle va a la traza).
        public const string MensajeErrorGuardar = "Ocurrió un error al guardar los parámetros. Inténtelo de nuevo.";

        private UnidadTrabajoDPI _db;
        // Unidad de trabajo de la petición, limitada al proyecto de sesión validado por [ProyectoActivo].
        public UnidadTrabajoDPI Db => _db ?? (_db = new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session).Value));

        // GET: Parametros — la fila del proyecto activo (la de valores por defecto si faltara).
        public ActionResult Index()
        {
            Parametros model = Db.ParametrosRepository.Get().FirstOrDefault() ?? ParametrosPorDefecto.Crear(Db.IdProyecto);
            ViewBag.Title = "Parámetros";
            ViewBag.parentMenu = "";
            ViewBag.childMenu = "par-child1";
            return View(model);

        }

        // POST: Parametros/Guardar — actualiza los parámetros del proyecto de SESIÓN. Del modelo posteado solo se toman
        // los campos editables (su idProyecto se ignora); valorRelFuerte lo recalcula después ActIndicadorRelMixta.
        // El token antiforgery lo valida [ValidarAntiForgeryTokenAjax] (cabecera que añade DPI-common.js).
        [HttpPost]
        public ActionResult Guardar(Parametros param)
        {
            var validator = new ParametrosValidator();
            var results = validator.Validate(param);
            results.AddToModelState(ModelState, "parametros");
            if (ModelState.IsValid)
            {
                try
                {
                    using (Indicadores ind = new Indicadores(Db.IdProyecto))
                    {
                        // Fila del proyecto leída con la unidad de los indicadores, que la guarda junto con las relaciones.
                        Parametros fila = ind.Db.ParametrosRepository.Consulta().FirstOrDefault();
                        if (fila == null)
                        {
                            fila = ParametrosPorDefecto.Crear(ind.Db.IdProyecto);
                            ind.Db.ParametrosRepository.Insert(fila);
                        }
                        CopiarEditables(param, fila);
                        ind.ActIndicadorRelMixta(fila);
                    }

                    return Json(new ProjectActionResult()
                    {
                        ActionName = "Parámetros",
                        ActionMessage = "Se han actualizado los Parámetros del Sistema.",
                        ActionType = "info",
                        Data = new { },
                        Success = true,
                    }, JsonRequestBehavior.AllowGet);
                }
                catch (Exception e)
                {
                    // El texto de la excepción (EF, SQL...) no se envía al navegador: va a la traza.
                    System.Diagnostics.Trace.TraceError("Parametros.Guardar (proyecto {0}): {1}", ProyectoSesion.IdProyecto(Session), e);
                    return Json(new ProjectActionResult()
                    {
                        ActionName = "Parámetros",
                        ErrorMessage = MensajeErrorGuardar,
                        ActionType = "error",
                        Data = new { },
                        Success = false,
                        HasValidationErrors = false
                    }, JsonRequestBehavior.AllowGet);
                }
            }
            else
            {
                var saveResponse = new ProjectActionResult()
                {
                    ActionName = "Parámetros",
                    ErrorMessage = "Existen valores erróneos, por favor, rectifíquelos",
                    ActionType = "error",
                    Success = false,
                    HasValidationErrors = true,
                    Errors = ModelState.ToDictionary(
                        ms => ms.Key,
                        ms => ms.Value.Errors.Select(e => e.ErrorMessage).ToArray()
                    ).Where(ms => ms.Value.Any())
                };
                return Json(saveResponse, JsonRequestBehavior.AllowGet);
            }
        }

        // Campos que el usuario edita en Parametros/Index.
        private static void CopiarEditables(Parametros origen, Parametros destino)
        {
            destino.porVentas = origen.porVentas;
            destino.porPedidos = origen.porPedidos;
            destino.porPeso = origen.porPeso;
            destino.porCoincidencia = origen.porCoincidencia;
            destino.nroSimulaciones = origen.nroSimulaciones;
            destino.nroIndividuos = origen.nroIndividuos;
            destino.porAlmacen = origen.porAlmacen;
            destino.valorRelFuerte = origen.valorRelFuerte;
            destino.corrVentas = origen.corrVentas;
            destino.corrRelaciones = origen.corrRelaciones;
            destino.incluirSolInicial = origen.incluirSolInicial;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _db != null)
            {
                _db.Dispose();
                _db = null;
            }
            base.Dispose(disposing);
        }
    }
}
