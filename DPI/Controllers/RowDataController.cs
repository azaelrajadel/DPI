using DPI.Filters;
using DPI.Models.Clases;
using DPI.ViewModel;
using ExcelDataReader;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace DPI.Controllers
{
    [ProyectoActivo]
    [ValidarAntiForgeryTokenAjax]
    public class RowDataController : PlantillaController
    {
        // Muestra de RowData: la vista qRowData ya no lleva TOP (5), se acota aquí con un orden determinista.
        private List<qRowData> PrimerasLineas()
        {
            return Db.qRowDataRepository.Consulta().OrderBy(r => r.linea).Take(5).ToList();
        }

        public ActionResult Datos()
        {
            ViewBag.parentMenu = "iniciales-parent";
            ViewBag.childMenu = "rwdImp-child1";

            vRows vDatos = new vRows();
            
            using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
            {
                connection.Open();

                string query = "SELECT count(*) as TotalFilas FROM RowData WHERE idProyecto = @idProyecto";
                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                    vDatos.cantidadTotal = Convert.ToInt32(command.ExecuteScalar());
                    vDatos.data = PrimerasLineas();
                    
                }
            return View(vDatos);

            }

        }

        public ActionResult GetUpdatedTableData()
        {
            List<qRowData> dataList = PrimerasLineas();
            return PartialView("_Top5DataRow", dataList);
        }



        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public ActionResult Importar(HttpPostedFileBase file)
        //{
        //    if (file != null)
        //    {
        //        try
        //        {
        //            if (file.FileName.EndsWith(".xls") || file.FileName.EndsWith(".xlsx") || file.FileName.EndsWith(".xlsm"))
        //            {
        //                UploadRecordsToDataBase(file);
        //                return RedirectToAction("Datos", new { importar = 1 });
        //            }
        //            else
        //            {
        //                if (file.FileName.EndsWith(".csv"))
        //                {
        //                    //UploadRecordsToDataBaseCSV(file);
        //                    return IniciarImportacion(file);
        //                    //return Json(new { success = true, importar = 1 });
        //                }

        //                return Json(new { success = true, importar = 4 });
        //            }
        //        }
        //        catch (Exception e)
        //        {
        //            return Json(new { success = true, importar = 2 });
        //        }
        //    }
        //    else
        //    {
        //        return Json(new { success = true, importar = 2 });
        //    }
        //}
        [HttpPost]
        public ActionResult Importar(HttpPostedFileBase file)
        {
            // La extensión (.csv, sin distinguir mayúsculas) la comprueba IniciarImportacion.
            return IniciarImportacion(file);
        }

        // Mensaje al usuario si la importación no puede arrancar por un error inesperado (el detalle va a la traza).
        public const string MensajeErrorImportar = "No se ha podido iniciar la importación. Recargue la página e inténtelo de nuevo.";

        private static bool EsCsv(string nombreArchivo)
        {
            return string.Equals(Path.GetExtension(nombreArchivo ?? ""), ".csv", StringComparison.OrdinalIgnoreCase);
        }

        //public ActionResult IniciarImportacionExcel(HttpPostedFileBase file)
        //{
        //    try
        //    {
        //        if (file != null)
        //        {
        //            string fileName = Path.GetFileName(file.FileName);
        //            string path = Path.Combine(Server.MapPath("~/Content/Files/"), fileName);
        //            file.SaveAs(path);

        //            var importId = IS_RowData.Instance.StartImportExcel(path);
        //            return Json(new { success = true, importId });
        //        }
        //        return Json(new { success = false, message = "No se seleccionó ningún archivo." });
        //    }
        //    catch (Exception ex)
        //    {
        //        return Json(new { success = false, message = ex.Message });
        //    }
        //}




        private ActionResult IniciarImportacion(HttpPostedFileBase file)
        {
            try
            {
                if (file != null)
                {
                    if (!EsCsv(file.FileName))
                        return Json(new { success = false, message = "Formato de archivo no soportado." });

                    int idProyecto = Db.IdProyecto;
                    if (ProyectoOcupado.Hay(idProyecto))
                        return Json(new { success = false, message = "El proyecto tiene un proceso en curso." });

                    // Nombre único por importación; IS_RowData elimina el fichero al terminar (éxito o error).
                    string carpeta = ArchivosImportacion.PrepararCarpeta(Server.MapPath(ArchivosImportacion.CarpetaVirtual));
                    string path = ArchivosImportacion.RutaTemporal(carpeta, idProyecto, file.FileName);
                    string importId = null;
                    try
                    {
                        file.SaveAs(path);
                        importId = IS_RowData.Para(idProyecto).StartImport(path);
                    }
                    finally
                    {
                        // Si no llegó a arrancar (SaveAs falló o ya había una importación), no queda el fichero.
                        if (importId == null) ArchivosImportacion.Eliminar(path);
                    }

                    if (importId == null)
                        return Json(new { success = false, message = "El proyecto tiene un proceso en curso." });
                    return Json(new { success = true, importId });
                }

                return Json(new { success = false, message = "No se seleccionó ningún archivo." });
            }
            catch (Exception ex)
            {
                // El texto de la excepción (rutas, SQL...) no se envía al navegador: va a la traza.
                System.Diagnostics.Trace.TraceError("RowData.Importar (proyecto {0}): {1}", Db.IdProyecto, ex);
                return Json(new { success = false, message = MensajeErrorImportar });
            }
        }






        [HttpPost]
        public ActionResult GetImportStatus(string id)
        {
            var status = IS_RowData.Para(Db.IdProyecto).GetImportStatus(id);
            // Id desconocido para el proyecto: estado de error para que la vista deje de sondear.
            return Json(status ?? new ImportStatus { Id = id, Status = "Error: No se encontró la importación en curso." });
        }

        [HttpPost]
        public ActionResult DetenerImportacion(string id)
        {
            try
            {
                IS_RowData.Para(Db.IdProyecto).DetenerEjecucion(id);
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("RowData.DetenerImportacion (proyecto {0}): {1}", Db.IdProyecto, ex);
                return Json(new { success = false, message = "No se ha podido detener la importación. Recargue la página." });
            }
        }





        // Parámetros del proyecto; si faltara su fila, los valores por defecto (como Parametros/Index), para que las
        // pantallas de Datos Calculados no fallen.
        private Parametros ParametrosDelProyecto()
        {
            return Db.ParametrosRepository.Get().FirstOrDefault() ?? DPI.Servicios.ParametrosPorDefecto.Crear(Db.IdProyecto);
        }

        public ActionResult Relaciones()
        {
            List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();
            List<string> nombres = articulos.Select(a => a.descripcion).ToList();

            List<CalcIncidenciaConjunta> incidencias = Db.CalcIncidenciaConjuntaRepository.Get().ToList();
            Parametros param = ParametrosDelProyecto();

            // (Aquí se creaba un RelacionAnalyzer cuyo resultado no se usaba: eliminado; las filas las calcula RenderTableRows.)
            MatrizCoincidencia matriz = new MatrizCoincidencia
            {
                //Datos = pedidos,
                Columnas = nombres,
                valorRelFuerte = param.valorRelFuerte,
                indPorcentual = (double)param.porCoincidencia
            };

            ViewBag.parentMenu = "resDatos-parent";
            ViewBag.childMenu = "mat-child1";
            return View(matriz);
           
        }

        public ActionResult RenderTableRows(int startIndex, int count)
        {
            try
            {
                List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();
                List<string> nombres = articulos.Select(a => a.descripcion).ToList();
                List<CalcIncidenciaConjunta> incidencias = Db.CalcIncidenciaConjuntaRepository.Get().ToList();

                List<vRowData> rowsToRender = RowDataHandler.RowsToRender(articulos, incidencias, startIndex, count);
                Parametros param = ParametrosDelProyecto();

                Db.Context.Database.Connection.Close();

                ViewBag.parentMenu = "";
                ViewBag.childMenu = "mat-child1";
                return PartialView("_TableRows", new TableRowsViewModel
                {
                    Rows = rowsToRender,
                    Columnas = nombres,
                    ValorRelFuerte = param.valorRelFuerte
                });
            }
            catch (Exception e)
            {
                return ErrorAlCargarFilas(e);
            }

        }

        // Respuesta de RenderTableRows cuando falla: JSON con el mensaje para el usuario (la vista lo muestra como texto).
        // AllowGet: la petición es GET; sin él MVC lanzaba una excepción y respondía 500 sin el mensaje.
        [NonAction]
        public static JsonResult ErrorAlCargarFilas(Exception e)
        {
            System.Diagnostics.Trace.TraceError("RenderTableRows: {0}", e);
            string mensaje = e is OutOfMemoryException
                ? "Se ha alcanzado el límite de memoria. No se pueden cargar más filas."
                : "Ocurrió un error inesperado al cargar las filas.";
            return new JsonResult
            {
                Data = new { success = false, message = mensaje },
                JsonRequestBehavior = JsonRequestBehavior.AllowGet
            };
        }

        public ActionResult Resumen()
        {
            IEnumerable<IndicadoresTop20> top20IndicesNombres = Db.IndicadoresTop20Repository.Get().OrderByDescending(x => x.ventas);
            IEnumerable<IndicadoresRelMixtas> relacionesMixtas = Db.IndicadoresRelMixtasRepository.Get().OrderByDescending(x => x.cantidad);
            Parametros param = ParametrosDelProyecto();

            vResRowData resumen = new vResRowData
            {
                top20Indices = top20IndicesNombres,
                relacionesMixtas = relacionesMixtas,
                valorRelFuerte = param.valorRelFuerte,
                indPorcentual = (double)param.porCoincidencia
            };

            ViewBag.parentMenu = "resDatos-parent";
            ViewBag.childMenu = "resRD-child1";
            return View(resumen);

        }


    }


    
}
