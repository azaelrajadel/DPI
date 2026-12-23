using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Data.Entity.Core.Metadata.Edm;
using System.Data.Entity.Infrastructure;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using DPI.Controllers;
using DPI.Models.Clases;
using DPI.Servicios;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    // Paso 4 de "Actualizar" (Actualizar Indicadores): las descripciones de IndicadoresTop20 e IndicadoresRelMixtas
    // eran varchar(50) y las de Articulo admiten 100 (p. ej. DESC100 del Maestro_01): el paso fallaba con
    // "Los datos de cadena o binarios se truncarian" (sp_IndicadoresTop20) o con DbEntityValidationException
    // (relaciones mixtas). Proyectos de prueba "__diag__", borrados en finally.
    [TestClass]
    public class IndicadoresTests
    {
        private static readonly string Desc100 = "Descripción de cien caracteres exactos con tildes y eñes para el artículo DESC100 del maestro ÑÑÑÑÑÑ";

        private static int CrearProyecto(bool conParametros = true)
        {
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = "__diag__", cliente = "diag", elaborado = "d", aprobado = "d", fecha = DateTime.Now, idUsuario = "u-test-ayuda" };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
                if (conParametros)
                {
                    ctx.Parametros.Add(ParametrosPorDefecto.Crear(p.idProyecto));
                    ctx.SaveChanges();
                }
                return p.idProyecto;
            }
        }

        private static int Articulo(int p, string codigo, string descripcion, int ventas, int ordenes)
        {
            return int.Parse(AyudaImport.Filas(
                "INSERT INTO dbo.Articulo (codigo, descripcion, peso, ventas, ordenes, ubicacion, idProyecto) OUTPUT INSERTED.id VALUES (@p1, @p2, 1, @p3, @p4, 0, @p0)",
                p, codigo, descripcion, ventas, ordenes).Single());
        }

        // Proyecto minimo: 5 articulos (top 20% = 1: "TOP"), el de 100 caracteres fuera del top y relacionado con el.
        private static int Minimo(int p, out int top, out int largo)
        {
            top = Articulo(p, "TOP", "Artículo más vendido", 1000, 100);
            largo = Articulo(p, "DESC100", Desc100, 5, 2);
            Articulo(p, "B", "b", 3, 1);
            Articulo(p, "C", "c", 2, 1);
            Articulo(p, "D", "d", 1, 1);
            AyudaImport.Ejecutar("INSERT INTO dbo.CalcIncidenciaConjunta (idArticuloA, idArticuloB, cantidad, idProyecto) VALUES (@p1, @p2, 10, @p0)", p, top, largo);
            return p;
        }

        [TestMethod]
        public void Desc100_TieneCienCaracteres()
        {
            Assert.AreEqual(100, Desc100.Length);
        }

        // Modelo EF (conceptual y de almacen): las descripciones de los indicadores admiten 100, como Articulo.
        [TestMethod]
        public void Modelo_DescripcionesDeIndicadores_Longitud100()
        {
            using (var ctx = new DPIEntities())
            {
                var mw = ((IObjectContextAdapter)ctx).ObjectContext.MetadataWorkspace;
                foreach (var espacio in new[] { DataSpace.CSpace, DataSpace.SSpace })
                {
                    var rel = mw.GetItems<EntityType>(espacio).Single(t => t.Name == "IndicadoresRelMixtas");
                    Assert.AreEqual(100, rel.Properties["descripcionA"].MaxLength, espacio + " descripcionA");
                    Assert.AreEqual(100, rel.Properties["descripcionB"].MaxLength, espacio + " descripcionB");
                    var top = mw.GetItems<EntityType>(espacio).Single(t => t.Name == "IndicadoresTop20");
                    Assert.AreEqual(100, top.Properties["descripcion"].MaxLength, espacio + " Top20.descripcion");
                }
            }
        }

        [TestMethod, TestCategory("BD")]
        public void BD_DescripcionesDeIndicadores_Varchar100NotNull()
        {
            var r = AyudaImport.Filas(@"SELECT OBJECT_NAME(c.object_id) + '.' + c.name + ' ' + TYPE_NAME(c.user_type_id) + '(' + CAST(c.max_length AS varchar(10)) + ') ' + CASE c.is_nullable WHEN 0 THEN 'NOT NULL' ELSE 'NULL' END
                FROM sys.columns c
                WHERE (c.object_id = OBJECT_ID('dbo.IndicadoresRelMixtas') AND c.name IN ('descripcionA', 'descripcionB'))
                   OR (c.object_id = OBJECT_ID('dbo.IndicadoresTop20') AND c.name = 'descripcion')
                ORDER BY 1");
            CollectionAssert.AreEqual(new[]
            {
                "IndicadoresRelMixtas.descripcionA varchar(100) NOT NULL",
                "IndicadoresRelMixtas.descripcionB varchar(100) NOT NULL",
                "IndicadoresTop20.descripcion varchar(100) NOT NULL"
            }, r);
        }

        // sp_IndicadoresTop20 con un articulo de 100 caracteres dentro del top 20% (antes: error 8152 de truncamiento).
        [TestMethod, TestCategory("BD")]
        public void ActIndicadorTop20_DescripcionDe100EnElTop_SeGuardaCompleta()
        {
            int p = CrearProyecto();
            try
            {
                int largo = Articulo(p, "DESC100", Desc100, 1000, 100);
                for (int i = 0; i < 4; i++) Articulo(p, "A" + i, "a" + i, 1 + i, 1);
                using (var ind = new Indicadores(p)) ind.ActIndicadorTop20();
                CollectionAssert.AreEqual(new[] { largo + "|" + Desc100 + "|1000" },
                    AyudaImport.Filas("SELECT id, descripcion, ventas FROM dbo.IndicadoresTop20 WHERE idProyecto = @p0", p));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        // Relaciones mixtas con un articulo de 100 caracteres (antes: DbEntityValidationException al guardar).
        [TestMethod, TestCategory("BD")]
        public void ActIndicadorRelMixta_DescripcionDe100_SeGuardaCompleta()
        {
            int p = CrearProyecto();
            try
            {
                Minimo(p, out int top, out int largo);
                using (var ind = new Indicadores(p)) ind.ActIndicadorRelMixta();
                CollectionAssert.AreEqual(new[] { top + "|Artículo más vendido|" + largo + "|" + Desc100 + "|10|0" },
                    AyudaImport.Filas("SELECT idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @p0", p));
                Assert.AreEqual("10", AyudaImport.Filas("SELECT valorRelFuerte FROM dbo.Parametros WHERE idProyecto = @p0", p).Single());
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        // Si el guardado falla, el paso no deja el proyecto a medias: las relaciones mixtas anteriores se conservan
        // (antes se borraban en otra conexion antes de guardar).
        [TestMethod, TestCategory("BD")]
        public void ActIndicadorRelMixta_SiFallaElGuardado_ConservaLasRelacionesAnteriores()
        {
            int p = CrearProyecto(), otro = CrearProyecto();
            try
            {
                Minimo(p, out int top, out int largo);
                AyudaImport.Ejecutar("INSERT INTO dbo.IndicadoresRelMixtas (idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia, idProyecto) VALUES (@p1, 'previa A', @p2, 'previa B', 7, 3, @p0)", p, top, largo);
                var antes = AyudaImport.Estado(p);

                // Parametros de otro proyecto: el guardado lo rechaza.
                var ajenos = ParametrosPorDefecto.Crear(otro);
                using (var ind = new Indicadores(p))
                    Assert.ThrowsException<InvalidOperationException>(() => ind.ActIndicadorRelMixta(ajenos));

                CollectionAssert.AreEqual(antes, AyudaImport.Estado(p));
                Assert.AreEqual("63", AyudaImport.Filas("SELECT valorRelFuerte FROM dbo.Parametros WHERE idProyecto = @p0", p).Single());
            }
            finally { AyudaImport.EliminarProyecto(p); AyudaImport.EliminarProyecto(otro); }
        }

        // Los 4 pasos de "Actualizar" por el controlador, dos veces seguidas (reintentar no falla y da lo mismo).
        [TestMethod, TestCategory("BD")]
        public void Actualizar_LosCuatroPasos_DosVecesSeguidas_Exito()
        {
            int p = CrearProyecto();
            try
            {
                Articulo(p, "TOP", "Artículo más vendido", 0, 0);
                Articulo(p, "DESC100", Desc100, 0, 0);
                for (int i = 0; i < 3; i++) Articulo(p, "A" + i, "a" + i, 0, 0);
                for (int n = 1; n <= 6; n++)
                {
                    AyudaImport.CrearRowData(p, "P" + n, "DESC100", 100);   // el mas vendido: entra en el top 20
                    AyudaImport.CrearRowData(p, "P" + n, "TOP", 50);
                    AyudaImport.CrearRowData(p, "P" + n, "A" + (n % 3), 1);
                }
                AyudaImport.CrearRowData(p, "P9", "NOEXISTE", 1);

                List<string> primera = null;
                for (int vez = 1; vez <= 2; vez++)
                {
                    foreach (var paso in new Func<WarehouseController, ActionResult>[]
                    {
                        c => c.ActualizarTablaPedidos(), c => c.ActualizarVentasLineas(),
                        c => c.ActualizarRelacionesProductos(), c => c.ActualizarIndicadores()
                    })
                    {
                        var r = ConAlmacen(p, paso);
                        Assert.AreEqual(true, Propiedad(r, "success"), "vez " + vez + ": " + Mensaje(r));
                    }
                    var estado = AyudaImport.Estado(p).Where(f => !f.StartsWith("RowData")).ToList();
                    Assert.IsTrue(estado.Any(f => f.StartsWith("Top20 ") && f.Contains(Desc100)), "DESC100 en el top 20: " + string.Join(" ; ", estado));
                    Assert.IsTrue(estado.Any(f => f.StartsWith("RelMixtas ")), "hay relaciones mixtas");
                    if (primera == null) primera = estado;
                    else CollectionAssert.AreEqual(primera, estado, "repetir da el mismo resultado");
                }
                using (var db = new DPI.DAL.Repositorios.UnidadTrabajoDPI(p))
                    Assert.AreEqual(2, MenuProyecto.Calcular(db), "tras Actualizar el menu queda en el nivel 2");
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        // Error en el paso 4: mensaje legible para el usuario (sin detalle interno), success = false.
        [TestMethod, TestCategory("BD")]
        public void ActualizarIndicadores_ConError_MensajeLegibleSinDetalleInterno()
        {
            int p = CrearProyecto(conParametros: false);
            try
            {
                var r = ConAlmacen(p, c => c.ActualizarIndicadores());
                Assert.AreEqual(false, Propiedad(r, "success"));
                Assert.AreEqual(WarehouseController.MensajeErrorTarea, Mensaje(r));
            }
            finally { AyudaImport.EliminarProyecto(p); }
        }

        [TestMethod]
        public void MensajeErrorTarea_DiceQueHacerSinDetalleInterno()
        {
            StringAssert.Contains(WarehouseController.MensajeErrorTarea, "«Iniciar Actualización»");
            var datos = WarehouseController.ErrorDeTarea("Actualizar Tabla de Pedidos",
                new InvalidOperationException("Error en dbo.sp_X: los datos de cadena se truncarían en C:\\ruta"));
            Assert.AreEqual(false, datos.GetType().GetProperty("success").GetValue(datos));
            string texto = (string)datos.GetType().GetProperty("message").GetValue(datos);
            Assert.AreEqual(WarehouseController.MensajeErrorTarea, texto);
            Assert.IsFalse(texto.Contains("dbo.") || texto.Contains("sp_") || texto.Contains("C:\\"), texto);
        }

        // Las 4 acciones de Actualizar responden con ErrorDeTarea (nada de ex.Message crudo).
        [TestMethod]
        public void Actualizar_LasCuatroAccionesUsanElMensajeLegible()
        {
            string fuente = File.ReadAllText(RutaWeb(@"Controllers\WarehouseController.cs"));
            foreach (var t in new[] { "Actualizar Tabla de Pedidos", "Actualizar Ventas y Líneas", "Actualizar Relaciones entre Productos", "Actualizar Indicadores" })
                StringAssert.Contains(fuente, "return Json(ErrorDeTarea(\"" + t + "\", ex));");
            Assert.IsFalse(fuente.Contains("message = ex.Message"), "no se devuelve el mensaje crudo de la excepcion");
        }

        // La vista muestra el mensaje del servidor junto al nombre de la tarea, escapado, en la ventana de alerta.
        [TestMethod]
        public void Actualizar_Vista_MuestraElMensajeDelServidor()
        {
            string vista = File.ReadAllText(RutaWeb(@"Views\Warehouse\Actualizar.cshtml"));
            int ramas = Regex.Matches(vista,
                @"showAlert\('error', 'Actualización de Tablas', escaparHtml\(mensajeErrorTarea\(task, (data|xhr && xhr\.responseJSON)\)\), 'Aceptar'\);\s*\$\(""#spinner""\)\.hide\(\);\s*\$\(""#startButton""\)\.prop\('disabled', false\);").Count;
            Assert.AreEqual(2, ramas, "rama success:false y rama error");
            // message, o ErrorMessage/ActionMessage de los filtros (funcion comun de DPI-common.js).
            StringAssert.Contains(vista, "var mensaje = mensajeDeRespuesta(data, '');");
            Assert.IsFalse(vista.Contains("showMessage"));
            foreach (var n in new[] { "Actualizar Tabla de Pedidos", "Actualizar Ventas y Líneas", "Actualizar Relaciones entre Productos", "Actualizar Indicadores" })
                StringAssert.Contains(vista, "nombre: \"" + n + "\"");
        }

        // ---------- Utilidades ----------

        private static string RutaWeb(string relativa)
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\DPI", relativa));
        }

        private static ActionResult ConAlmacen(int idProyecto, Func<WarehouseController, ActionResult> accion)
        {
            using (var c = new WarehouseController())
            {
                var s = new SesionFalsa();
                s["idUsuario"] = "u-test-ayuda";
                s["idProyecto"] = idProyecto;
                c.ControllerContext = new ControllerContext(new HttpContextFalso(s), new RouteData(), c);
                return accion(c);
            }
        }

        private static object Propiedad(ActionResult r, string nombre)
        {
            var json = r as JsonResult;
            Assert.IsNotNull(json, "se esperaba JsonResult");
            var prop = json.Data.GetType().GetProperty(nombre);
            Assert.IsNotNull(prop, "falta la propiedad " + nombre);
            return prop.GetValue(json.Data);
        }

        private static string Mensaje(ActionResult r)
        {
            var prop = (r as JsonResult)?.Data?.GetType().GetProperty("message");
            return prop == null ? null : (string)prop.GetValue(((JsonResult)r).Data);
        }

        private class SesionFalsa : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> valores = new Dictionary<string, object>();
            public override object this[string name]
            {
                get { object v; return valores.TryGetValue(name, out v) ? v : null; }
                set { valores[name] = value; }
            }
        }

        private class PeticionFalsa : HttpRequestBase
        {
            private readonly NameValueCollection cabeceras = new NameValueCollection();
            public override NameValueCollection Headers { get { return cabeceras; } }
            public override string this[string key] { get { return cabeceras[key]; } }
        }

        private class HttpContextFalso : HttpContextBase
        {
            private readonly HttpSessionStateBase sesion;
            private readonly HttpRequestBase peticion = new PeticionFalsa();
            private readonly System.Collections.IDictionary items = new System.Collections.Hashtable();
            public HttpContextFalso(HttpSessionStateBase s) { sesion = s; }
            public override HttpSessionStateBase Session { get { return sesion; } }
            public override HttpRequestBase Request { get { return peticion; } }
            public override System.Collections.IDictionary Items { get { return items; } }
        }
    }
}
