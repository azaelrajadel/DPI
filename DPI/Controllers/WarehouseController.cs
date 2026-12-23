
using ClosedXML.Excel;
using DPI.DAL.Repositorios;
using DPI.Filters;
using DPI.Servicios;
using DPI.Models.Clases;
using DPI.ViewModel;

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.Entity;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.SessionState;

namespace DPI.Controllers
{
    // ReadOnly (no Disabled): necesita leer el idProyecto de la sesión; los sondeos de estado no escriben en ella.
    // [ProyectoActivo] deja el nivel del menú en HttpContext.Items (la sesión de solo lectura no se escribe).
    [SessionState(SessionStateBehavior.ReadOnly)]
    [Authorize]
    [ProyectoActivo]
    [ValidarAntiForgeryTokenAjax]
    public class WarehouseController : Controller
    {

        private UnidadTrabajoDPI _db;
        // Unidad de trabajo de la petición, limitada al proyecto de sesión validado por [ProyectoActivo]; se libera en
        // Dispose (los procesos en segundo plano usan su propia unidad).
        public UnidadTrabajoDPI Db => _db ?? (_db = new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session).Value));

        protected override void Dispose(bool disposing)
        {
            if (disposing && _db != null)
            {
                _db.Dispose();
                _db = null;
            }
            base.Dispose(disposing);
        }



        public ActionResult Actualizar()
        {
            ViewBag.Title = "Actualizar Tablas del Sistema";
            ViewBag.parentMenu = "iniciales-parent";
            ViewBag.childMenu = "wAct-child1";
            return View();
        }

        [HttpPost]
        public ActionResult ActualizarTablaPedidos()
        {
            try
            {
                // Hasta que el paso 4 termine bien, la actualización no está completa (menú en nivel 1).
                MenuProyecto.MarcarActualizacion(Db.IdProyecto, false);
                using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
                {
                    connection.Open();
                    using (var command = new SqlCommand("EXEC dbo.TransfRowDataToPedidos @idProyecto", connection))
                    {
                        command.CommandTimeout = 0;
                        command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                        command.ExecuteNonQuery();
                    }
                    // Líneas de RowData del proyecto que no han pasado a Pedido porque su código no está en el maestro
                    // (informativo: la vista avisa al terminar; si el recuento falla no se cortan los pasos siguientes).
                    int descartadas = ContarDescartes(() =>
                    {
                        using (var command = new SqlCommand(@"
                            SELECT COUNT(*) FROM dbo.RowData r
                            WHERE r.idProyecto = @idProyecto
                              AND NOT EXISTS (SELECT 1 FROM dbo.Articulo a WHERE a.idProyecto = @idProyecto AND a.codigo = r.codProd)", connection))
                        {
                            command.CommandTimeout = 0;
                            command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                            return Convert.ToInt32(command.ExecuteScalar());
                        }
                    });
                    return Json(new { success = true, descartadas });
                }
            }
            catch (Exception ex)
            {
                return Json(ErrorDeTarea("Actualizar Tabla de Pedidos", ex));
            }
        }

        // Mensaje para el usuario cuando falla una tarea de "Actualizar" (la vista lo muestra junto al nombre de la tarea):
        // dice qué hacer, porque los cuatro pasos se pueden repetir. El detalle técnico (excepción, SQL, rutas) no se
        // envía al navegador: va a la traza, con el nombre de la tarea.
        internal const string MensajeErrorTarea = "No se ha podido completar la tarea. Vuelva a pulsar «Iniciar Actualización» para repetir la actualización; si el error se repite, consulte con el administrador.";

        internal static object ErrorDeTarea(string tarea, Exception ex)
        {
            System.Diagnostics.Trace.TraceError("Actualizar, tarea «{0}»: {1}", tarea, ex);
            return new { success = false, message = MensajeErrorTarea };
        }

        // Recuento informativo de descartes: si falla se registra y se devuelve 0.
        internal static int ContarDescartes(Func<int> contar)
        {
            try
            {
                return contar();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Recuento de líneas de RowData descartadas: {0}", ex);
                return 0;
            }
        }

        [HttpPost]
        public ActionResult ActualizarVentasLineas()
        {
            try
            {
                MenuProyecto.MarcarActualizacion(Db.IdProyecto, false);
                using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
                {
                    connection.Open();
                    using (var command = new SqlCommand("EXEC dbo.sp_ActualizarVentasYPedidos @idProyecto", connection))
                    {
                        command.CommandTimeout = 0;
                        command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                        command.ExecuteNonQuery();
                    }
                }
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(ErrorDeTarea("Actualizar Ventas y Líneas", ex));
            }
        }

        [HttpPost]
        public ActionResult ActualizarRelacionesProductos()
        {
            try
            {
                MenuProyecto.MarcarActualizacion(Db.IdProyecto, false);
                using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
                {
                    connection.Open();
                    using (var command = new SqlCommand("EXEC dbo.sp_RelacionarProductos @idProyecto", connection))
                    {
                        command.CommandTimeout = 0;
                        command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                        command.ExecuteNonQuery();
                    }
                }
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(ErrorDeTarea("Actualizar Relaciones entre Productos", ex));
            }
        }

        

        [HttpPost]
        public ActionResult ActualizarIndicadores()
        {
            try
            {
                MenuProyecto.MarcarActualizacion(Db.IdProyecto, false);
                using (Indicadores ind = new Indicadores(Db.IdProyecto))
                {
                    ind.ActIndicadorTop20();
                    ind.ActIndicadorRelMixta();
                }
                // Último paso terminado: la actualización está completa (el menú habilita Datos Calculados y Algoritmo).
                MenuProyecto.MarcarActualizacion(Db.IdProyecto, true);

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(ErrorDeTarea("Actualizar Indicadores", ex));
            }
        }







        public ActionResult Ubicar()
        {
            ViewBag.Title = "Algoritmo de Ubicación";
            ViewBag.parentMenu = "";
            ViewBag.childMenu = "dat-child1";
            return View(Db.ArticuloRepository.Get().Where(x => x.ventas > 0 && x.ordenes > 0).Count());
        }

        
        public ActionResult Ubicaciones(string sortOrder)
        {
            // Set default sorting order for each column
            ViewBag.ProductSortParm = String.IsNullOrEmpty(sortOrder) ? "product_desc" : "";
            ViewBag.OrdersSortParm = sortOrder == "orders_asc" ? "orders_desc" : "orders_asc";
            ViewBag.SalesSortParm = sortOrder == "sales_asc" ? "sales_desc" : "sales_asc";
            ViewBag.WeightSortParm = sortOrder == "weight_asc" ? "weight_desc" : "weight_asc";
            ViewBag.LocationSortParm = sortOrder == "location_asc" ? "location_desc" : "location_asc";

            List<Articulo> articulos = Db.ArticuloRepository.Get().Where(x => x.ubicacion > 0).ToList();

            // Apply sorting based on sortOrder
            switch (sortOrder)
            {
                case "product_desc":
                    articulos = articulos.OrderByDescending(a => a.id).ToList();
                    break;
                case "orders_asc":
                    articulos = articulos.OrderBy(a => a.ordenes).ToList();
                    break;
                case "orders_desc":
                    articulos = articulos.OrderByDescending(a => a.ordenes).ToList();
                    break;
                case "sales_asc":
                    articulos = articulos.OrderBy(a => a.ventas).ToList();
                    break;
                case "sales_desc":
                    articulos = articulos.OrderByDescending(a => a.ventas).ToList();
                    break;
                case "weight_asc":
                    articulos = articulos.OrderBy(a => a.peso).ToList();
                    break;
                case "weight_desc":
                    articulos = articulos.OrderByDescending(a => a.peso).ToList();
                    break;
                case "location_asc":
                    articulos = articulos.OrderBy(a => a.ubicacion).ToList();
                    break;
                case "location_desc":
                    articulos = articulos.OrderByDescending(a => a.ubicacion).ToList();
                    break;
                default:
                    articulos = articulos.OrderBy(a => a.id).ToList(); // Default sorting
                    break;
            }


            int cantA = Db.IndicadoresTop20Repository.Get().Count();
            List<IndicadoresRelMixtas> ind = Db.IndicadoresRelMixtasRepository.Get().OrderByDescending(a => a.cantidad).ToList();
            // Sin relaciones mixtas (proyecto pequeño o sin relaciones fuertes) las distancias quedan a 0 y la vista
            // muestra «-» (Max/Min/Average sobre una lista vacía lanzaban).
            bool hayRelaciones = ind.Count > 0;
            vResUbicacion ubi = new vResUbicacion
            {
                articulos = articulos,
                relacionesMixtas = ind,
                maxCantidad = hayRelaciones ? ind.Max(i => i.distancia) : 0,
                minCantidad = hayRelaciones ? ind.Min(i => i.distancia) : 0,
                avgCantidad = hayRelaciones ? (int)ind.Average(i => i.distancia) : 0,
                cantRefA = cantA
            };

            ViewBag.Title = "Resultados de la Ubicación";
            ViewBag.parentMenu = "";
            ViewBag.childMenu = "ubi-child1";
            return View(ubi);
        }

        // Plantilla del informe (solo lectura, nunca se sobrescribe).
        private const string PlantillaUbicaciones = "~/Content/Files/Ubicaciones.xlsx";

        public ActionResult UbicacionesXLS()
        {
            try
            {
                List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();
                List<IndicadoresRelMixtas> relaciones = Db.IndicadoresRelMixtasRepository.Get().OrderByDescending(x => x.cantidad).ToList();

                // Plantilla de solo lectura: se carga en memoria y el libro se genera y sirve desde un stream
                // (no se escribe ningún fichero en Content/Files).
                string plantilla = Server.MapPath(PlantillaUbicaciones);
                if (System.IO.File.Exists(plantilla))
                {
                    using (var entrada = new MemoryStream(System.IO.File.ReadAllBytes(plantilla)))
                    using (XLWorkbook wb = new XLWorkbook(entrada))
                    {
                        IXLWorksheet worksheet = wb.Worksheets.ElementAt(0);
                        int fila = 2;
                        foreach (Articulo articulo in articulos)
                        {
                            worksheet.Cell("A" + fila).Value = articulo.codigo;
                            worksheet.Cell("B" + fila).Value = articulo.descripcion;
                            worksheet.Cell("C" + fila).Value = articulo.ventas;
                            worksheet.Cell("D" + fila).Value = articulo.ordenes;
                            worksheet.Cell("E" + fila).Value = articulo.peso;
                            worksheet.Cell("F" + fila).Value = articulo.ubicacion;

                            fila += 1;
                        }
                        fila = 2;
                        foreach (IndicadoresRelMixtas rel in relaciones)
                        {
                            worksheet.Cell("I" + fila).Value = rel.descripcionA;
                            worksheet.Cell("J" + fila).Value = rel.descripcionB;
                            worksheet.Cell("K" + fila).Value = rel.cantidad;
                            worksheet.Cell("L" + fila).Value = rel.distancia;
                            fila += 1;
                        }

                        using (MemoryStream stream = new MemoryStream())
                        {
                            wb.SaveAs(stream);
                            return File(stream.ToArray(),
                                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                                "Ubicaciones_" + Db.IdProyecto + ".xlsx");
                        }
                    }
                }
                // Código HTTP de error real: la vista no descarga nada y muestra el aviso.
                return new HttpStatusCodeResult(HttpStatusCode.NotFound, "No se encuentra la plantilla del informe de ubicaciones.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("UbicacionesXLS: {0}", ex);
                // Texto fijo ASCII en la línea de estado (el detalle, que puede traer rutas o SQL, queda en la traza).
                return new HttpStatusCodeResult(HttpStatusCode.InternalServerError, "Error al generar el archivo Excel.");
            }

        }

        
        [HttpPost]
        public ActionResult OptimizeWarehouse()
        {
            var servicio = GeneticAlgorithmService.Para(Db.IdProyecto);
            var status = servicio.GetOptimizationStatus();
            //var status = _geneticAlgorithmService.GetOptimizationStatus();
            if (status == null && ProyectoOcupado.Hay(Db.IdProyecto))
            {
                return Json(new { success = false, message = "El proyecto tiene un proceso en curso." });
            }
            if (status == null)
            {
                // Copia desconectada (AsNoTracking): el proceso la usa después de liberar la unidad de la petición.
                Parametros model = Db.ParametrosRepository.Consulta().AsNoTracking().FirstOrDefault();

                // El servicio usa su propia unidad de trabajo (la de la petición se desecha al terminar).
                string id = servicio.StartOptimization(model);
                if (id == null)
                {
                    // Máximo de optimizaciones simultáneas del servidor alcanzado (DPI.MaxOptimizaciones), sin cola.
                    return Json(new { success = false, message = "Servidor ocupado, vuelva a intentarlo" });
                }
                return Json(new ProjectActionResult()
                {
                    ActionName = "Algoritmo Genético",
                    ActionMessage = "Se ha iniciado el algoritmo",
                    ActionType = "info",
                    Data = new
                    {
                        optimizationId = id
                    },
                    Success = true,
                }, JsonRequestBehavior.AllowGet);

            }
            else
            {
                return Json(new { success = false, message = "Ya hay una optimización en curso. Por favor, espere a que termine." });
            }

        }

        // Respuesta cuando el id recibido no es el del proceso del proyecto activo (p.ej. otra pestaña abrió otro
        // proyecto en la misma sesión): no se toca el proceso del proyecto activo.
        private const string MensajeProcesoAjeno = "El proceso pertenece a otro proyecto o ya no existe. Recargue la pagina.";

        private JsonResult ProcesoAjeno()
        {
            return Json(new { success = false, message = MensajeProcesoAjeno }, JsonRequestBehavior.AllowGet);
        }

        // true si id es el del proceso en curso del proyecto activo.
        private static bool EsElProcesoEnCurso(GeneticAlgorithmService servicio, string id)
        {
            var actual = servicio.GetOptimizationStatus();
            return !string.IsNullOrEmpty(id) && actual != null && actual.Id == id;
        }

        // Sin id (carga de Ubicar): estado del proyecto activo, con el id del proceso en curso para retomar el sondeo.
        // Con id: solo si es el del proceso en curso o el del último terminado del proyecto activo.
        public ActionResult OptimizationStatus(string id)
        {
            var servicio = GeneticAlgorithmService.Para(Db.IdProyecto);
            var status = servicio.GetOptimizationStatus();
            var lastResult = servicio.GetLastOptimizationResult();
            //var status = _geneticAlgorithmService.GetOptimizationStatus();

            if (!string.IsNullOrEmpty(id))
            {
                bool esSuyo = status != null
                    ? status.Id == id
                    : lastResult != null && (lastResult.Id == null || lastResult.Id == id);
                if (!esSuyo) return ProcesoAjeno();
            }

            if (status == null)
            {
                //var lastResult = _geneticAlgorithmService.GetLastOptimizationResult();
                //var lastResult = _geneticAlgorithmService.GetLastOptimizationResult();
                if (lastResult != null)
                {
                    return Json(new
                    {
                        status = "Completado",
                        progress = 100,
                        redirectUrl = Url.Action("Ubicaciones", "Warehouse"),
                        clearStorage = true
                    }, JsonRequestBehavior.AllowGet);
                }
                else
                {
                    return Json(new
                    {
                        status = "No iniciado",
                        progress = 0,
                        generation = 0,
                        maxGlobalValues = new List<string>(),
                        result = (object)null
                    }, JsonRequestBehavior.AllowGet);
                }
            }
        
            
            if (status.Status == "Completado")
            {
                return Json(new
                {
                    status = status.Status,
                    progress = status.Progress,
                    redirectUrl = Url.Action("Ubicaciones", "Warehouse")

                }, JsonRequestBehavior.AllowGet);

            }
            else {
                return Json(new
                {
                    id = status.Id,
                    status = status.Status,
                    progress = status.Progress,
                    generation = status.CurrentGeneration,
                    // Antes de la primera generación aún no hay solución intermedia.
                    maxGlobalValues = status.MaxGlobalValues ?? new List<string>()

                }, JsonRequestBehavior.AllowGet);
            }

            
        }
    

        // Detener, pausar y reanudar cambian el estado del proceso: solo POST (protegido por el filtro antiforgery).
        [HttpPost]
        public ActionResult DetenerOptimizacion(string id)
        {
            try
            {
                // Validar que se proporciona un ID
                if (string.IsNullOrEmpty(id))
                {
                    return new HttpStatusCodeResult(HttpStatusCode.BadRequest, "Se requiere un ID de optimización.");
                }

                var servicio = GeneticAlgorithmService.Para(Db.IdProyecto);
                if (!EsElProcesoEnCurso(servicio, id)) return ProcesoAjeno();

                // Detener la ejecución del algoritmo genético
                servicio.DetenerEjecucion(id);

                // Retornar una respuesta exitosa
                return Json(new { success = true, message = "Ejecución del algoritmo genético detenida." });
            }
            catch (Exception ex)
            {
                // El texto de la excepción no se envía al navegador: va a la traza.
                System.Diagnostics.Trace.TraceError("DetenerOptimizacion (proyecto {0}): {1}", Db.IdProyecto, ex);
                return Json(new { success = false, message = "Error al detener la ejecución del algoritmo genético. Recargue la página." });
            }
        }

        [HttpPost]
        public ActionResult PauseOptimization(string id)
        {
            try
            {
                var servicio = GeneticAlgorithmService.Para(Db.IdProyecto);
                if (!EsElProcesoEnCurso(servicio, id)) return ProcesoAjeno();
                servicio.PauseOptimization();
                return Json(new { success = true, message = "Optimización pausada." });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("PauseOptimization (proyecto {0}): {1}", Db.IdProyecto, ex);
                return Json(new { success = false, message = "Error al pausar la optimización. Recargue la página." });
            }
        }

        [HttpPost]
        public ActionResult ResumeOptimization(string id)
        {
            try
            {
                var servicio = GeneticAlgorithmService.Para(Db.IdProyecto);
                if (!EsElProcesoEnCurso(servicio, id)) return ProcesoAjeno();
                servicio.ResumeOptimization();
                return Json(new { success = true, message = "Optimización reanudada." });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ResumeOptimization (proyecto {0}): {1}", Db.IdProyecto, ex);
                return Json(new { success = false, message = "Error al reanudar la optimización. Recargue la página." });
            }
        }

        //[AsyncTimeout(300000)] // 5 minutos máximo
        //[HandleError(ExceptionType = typeof(SqlException), View = "DatabaseError")]
        //public async Task<ActionResult> Comparativa()
        //{
        //    try
        //    {
        //        var model = new vmComparativaDistancias();
        //        using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
        //        {
        //            await connection.OpenAsync();

        //            using (var command = new SqlCommand("sp_CalcularDistanciasComparativas", connection))
        //            {
        //                command.CommandType = CommandType.StoredProcedure;
        //                command.CommandTimeout = 300; // 5 minutos

        //                // 1. Configurar parámetro de salida
        //                var paramMetodo = new SqlParameter("@metodoOptimo", SqlDbType.NVarChar, 50)
        //                {
        //                    Direction = ParameterDirection.Output
        //                };
        //                command.Parameters.Add(paramMetodo);

        //                // 2. Ejecutar con optimizaciones
        //                using (var reader = await command.ExecuteReaderAsync(
        //                    CommandBehavior.SequentialAccess | CommandBehavior.SingleResult))
        //                {
        //                    if (await reader.ReadAsync())
        //                    {
        //                        // Verificar tipo real de cada columna
        //                        //var tipoCol0 = reader.GetFieldType(0);
        //                        //var tipoCol1 = reader.GetFieldType(1);

        //                        // Lectura segura con conversión explícita
        //                        model.DistanciaTotalAG = Convert.ToInt32(reader[0]);
        //                        model.DistanciaTotalK = Convert.ToInt32(reader[1]);
        //                        model.PromedioAG = Convert.ToDecimal(reader[2]);
        //                        model.PromedioK = Convert.ToDecimal(reader[3]);
        //                    }
        //                }

        //                // 4. Obtener valor del parámetro de salida
        //                model.MetodoOptimo = paramMetodo.Value.ToString();
        //            }
        //        }

        //        return View(model);
        //    }
        //    catch (SqlException ex)
        //    {
        //        // Loggear error (Ej: ELMAH)
        //        //Elmah.ErrorSignal.FromCurrentContext().Raise(ex);

        //        return View("Error", new HandleErrorInfo(ex, "Almacen", "CompararDistanciasOptimizado"));
        //    }
        //}
    }


}
