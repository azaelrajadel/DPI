using DPI.DAL.Repositorios;
using DPI.Servicios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace DPI.Controllers
{
    [Authorize]
    public abstract class PlantillaController : Controller
    {
        private UnidadTrabajoDPI _db;
        // Unidad de trabajo de la petición (el controlador es por petición), limitada al proyecto de sesión validado por
        // [ProyectoActivo] en las clases derivadas; se crea al usarla y se libera en Dispose.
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
    }
}
