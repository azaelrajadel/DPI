using FluentValidation.Mvc;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web;
using DPI.Servicios;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;

namespace DPI
{
    public class MvcApplication : System.Web.HttpApplication
    {
        protected void Application_Start()
        {
            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            BundleConfig.RegisterBundles(BundleTable.Bundles);

            FluentValidationModelValidatorProvider.Configure(provider => provider.AddImplicitRequiredValidator = false);

            // CSV de importaciones interrumpidas por un reciclado del pool (best-effort, no lanza).
            // También la carpeta de versiones anteriores (Content/Files), por si quedó alguno de antes del cambio.
            DPI.Models.Clases.ArchivosImportacion.LimpiarHuerfanos(Server.MapPath(DPI.Models.Clases.ArchivosImportacion.CarpetaVirtual), TimeSpan.FromHours(1));
            DPI.Models.Clases.ArchivosImportacion.LimpiarHuerfanos(Server.MapPath(DPI.Models.Clases.ArchivosImportacion.CarpetaVirtualAntigua), TimeSpan.FromHours(1));

            //TODO: Quitar para el entorno de producción
            //Eliminar en el AG
            string logPath = Server.MapPath("~/App_Data/ConsoleLog.txt");
            StreamWriter writer = new StreamWriter(logPath, true);
            writer.AutoFlush = true;
            Console.SetOut(writer);
            Console.SetError(writer);


        }

        protected void Session_Start()
        {
            ProyectoSesion.Cerrar(new HttpSessionStateWrapper(Session));
            Session["idUsuario"] = null;
        }

        protected void Session_End()
        {
            Session.Clear();
        }
    }
}
