using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace DPI.Controllers
{
    public class ProjectActionResult
    {
        public string ActionName { get; set; }
        public bool Success { get; set; }
        public string ActionType { get; set; }
        public string ActionMessage { get; set; }
        public string ErrorMessage { get; set; }
        public bool ActionRedirect { get; set; }
        public string RedirectUrl { get; set; }
        public object Data { get; set; }
        public bool HasValidationErrors { get; set; }
        public IEnumerable<KeyValuePair<string,string[]>> Errors { get; set; }

        public ProjectActionResult()
        {
            ActionName = "DPI";
            ActionType = "info";
            ActionMessage = "";
            ActionRedirect = false;
            RedirectUrl = "#";
            Success = true;
            ErrorMessage = "Ocurrió algún error";
            HasValidationErrors = false;
        }
    }
}