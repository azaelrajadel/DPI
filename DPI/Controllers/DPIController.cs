using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Web;
using System.Web.Mvc;

namespace DPI.Controllers
{
    [Authorize]
    public class DPIController : Controller
    {
        public ActionResult Index()
        {
            ViewBag.hrefAyuda = Url.Action("Index", "Help");
            return View();
        }

      
        public ActionResult Contacto()
        {
            ViewBag.Message = "Contáctenos";
            ViewBag.ShowMenu = false;
            return View();
        }


    }
}