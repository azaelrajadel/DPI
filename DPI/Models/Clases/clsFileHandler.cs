using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.IO;
using System.Web.Mvc;

namespace DPI.Models.Clases
{
    public static class clsFileHandler
    {
        public static void SaveFile(HttpPostedFileBase file, string path)
        {
            var data = new byte[file.ContentLength];
            file.InputStream.Read(data, 0, file.ContentLength);

            using (var sw = new System.IO.FileStream(path, System.IO.FileMode.Create))
            {
                sw.Write(data, 0, data.Length);
            }
        }

        public static void DeleteFile(string path)
        {
            if (System.IO.File.Exists(path))
            {
                try
                {
                    System.IO.File.Delete(path);
                }
                catch
                {
                    throw new IOException("Error en servidor al tratar de eliminar el archivo temporal de importación.");
                }

            }


        }
    }

    
}