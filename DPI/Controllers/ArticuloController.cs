using DPI.Filters;
using DPI.Models.Clases;
using DPI.ViewModel;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace DPI.Controllers
{
    [ProyectoActivo]
    [ValidarAntiForgeryTokenAjax]
    public class ArticuloController : PlantillaController
    {
        // Muestra del maestro: la vista qArticulo ya no lleva TOP (12), se acota aquí con un orden determinista.
        private List<qArticulo> PrimerosArticulos()
        {
            return Db.qArticuloRepository.Consulta().OrderBy(a => a.id).Take(12).ToList();
        }

        // GET: BDEstanteria
        public ActionResult Index()
        {
           //List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();

            vArticulo vDatos = new vArticulo();

            using (var connection = new SqlConnection(ConfigurationManager.ConnectionStrings["DPI"].ConnectionString))
            {
                connection.Open();

                string query = "SELECT count(*) as TotalFilas FROM Articulo WHERE idProyecto = @idProyecto";
                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@idProyecto", Db.IdProyecto);
                    vDatos.cantidadTotal = Convert.ToInt32(command.ExecuteScalar());
                    vDatos.data = PrimerosArticulos();

                }

                ViewBag.parentMenu = "iniciales-parent";
                ViewBag.childMenu = "art-child1";
                return View(vDatos);
            }
        }

        public ActionResult Resumen(string sortOrder)
        {
            // Set default sorting order for each column
            ViewBag.ProductSortParm = String.IsNullOrEmpty(sortOrder) ? "product_desc" : "";
            ViewBag.OrdersSortParm = sortOrder == "orders_asc" ? "orders_desc" : "orders_asc";
            ViewBag.SalesSortParm = sortOrder == "sales_asc" ? "sales_desc" : "sales_asc";
            
            List<Articulo> articulos = Db.ArticuloRepository.Get().ToList();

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
                
                default:
                    articulos = articulos.OrderBy(a => a.id).ToList(); // Default sorting
                    break;
            }

            ViewBag.parentMenu = "resDatos-parent";
            ViewBag.childMenu = "res-child1";
            return View(articulos);
        }

        
        // Mensaje al usuario si la importación no puede arrancar por un error inesperado (el detalle va a la traza).
        public const string MensajeErrorImportar = "No se ha podido iniciar la importación. Recargue la página e inténtelo de nuevo.";

        // Tamaño máximo del libro del maestro (se lee entero en memoria).
        public const int TamanoMaximoMaestro = 50 * 1024 * 1024;

        [HttpPost]
        public ActionResult Importar(HttpPostedFileBase file)
        {
            if (file != null && file.ContentLength > 0)
            {
                // Antes de leerlo a memoria.
                if (file.ContentLength > TamanoMaximoMaestro)
                    return Json(new { success = false, message = "El archivo supera el tamaño máximo permitido (50 MB)." });
                try
                {
                    if (ProyectoOcupado.Hay(Db.IdProyecto))
                        return Json(new { success = false, message = "El proyecto tiene un proceso en curso." });

                    // Leer archivo a byte array
                    byte[] fileBytes;
                    using (var memoryStream = new MemoryStream())
                    {
                        file.InputStream.CopyTo(memoryStream);
                        fileBytes = memoryStream.ToArray();
                    }

                    var importId = IS_Articulo.Para(Db.IdProyecto).StartImport(fileBytes);
                    if (importId == null)
                        return Json(new { success = false, message = "El proyecto tiene un proceso en curso." });
                    return Json(new { success = true, importId });
                }
                catch (Exception e)
                {
                    // El texto de la excepción (rutas, SQL...) no se envía al navegador: va a la traza.
                    System.Diagnostics.Trace.TraceError("Articulo.Importar (proyecto {0}): {1}", Db.IdProyecto, e);
                    return Json(new { success = false, message = MensajeErrorImportar });
                }
            }
            return Json(new { success = false, message = "No se seleccionó ningún archivo." });
        }


        [HttpGet]
        public ActionResult GetImportStatus(string id)
        {
            var status = IS_Articulo.Para(Db.IdProyecto).GetImportStatus(id);
            if (status == null)
            {
                // Id desconocido para el proyecto (otro proyecto, reciclado del pool...): la vista deja de sondear.
                return Json(new { success = false, message = "No se encontró la importación en curso." }, JsonRequestBehavior.AllowGet);
            }
            if (status.Status != null && (status.Status.StartsWith("Error") || status.Status == "Cancelado"))
            {
                // Mensaje del proceso (p. ej. códigos duplicados); la vista lo muestra como texto y deja de sondear.
                return Json(new { success = false, message = status.Status }, JsonRequestBehavior.AllowGet);
            }
            if (status.Status == "Completado")
            {
                var topArticulos = PrimerosArticulos();
                int totalArticulos = status.TotalLineas;
                return Json(new
                {
                    success = true,
                    isCompleted = true,
                    status = status.Status,
                    progress = status.Progress,
                    topArticulos = topArticulos,
                    totalArticulos = totalArticulos,
                    // Avisos de la importación (pesos redondeados o 0): la vista los muestra como texto.
                    avisos = status.Avisos ?? new string[0]
                }, JsonRequestBehavior.AllowGet);
            }
            return Json(new
            {
                success = true,
                isCompleted = false,
                // Texto de la fase (p. ej. "En progreso (validando el archivo)"): la vista lo muestra como texto.
                status = status.Status,
                progress = status.Progress
            }, JsonRequestBehavior.AllowGet);
        }





        [HttpPost]
        public ActionResult ActVentasPedidos()
        {
            try
            {
                Db.ExecuteStoreCommand("EXECUTE TransfRowDataToPedidos @p0", Db.IdProyecto);

                //return RedirectToAction("Resumen", new { sortOrder = "" });
                return Json(new ProjectActionResult()
                {
                    ActionName = "Resumen de Datos de los Artículos",
                    ActionMessage = "Se han actualizado los Datos.",
                    ActionType = "info",
                    Data = new { },
                    Success = true,
                }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.TraceError("Articulo.ActVentasPedidos (proyecto {0}): {1}", Db.IdProyecto, e);
                return Json(new ProjectActionResult()
                {
                    ActionName = "Resumen de Datos de los Artículos",
                    ErrorMessage = "Ocurrió un error al actualizar los datos. Inténtelo de nuevo.",
                    ActionType = "error",
                    Data = new { },
                    Success = false,
                    HasValidationErrors = false
                }, JsonRequestBehavior.AllowGet);
            }
        }
    }
}