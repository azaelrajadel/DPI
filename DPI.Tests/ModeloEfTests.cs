using System;
using System.Data.Entity.Core.Metadata.Edm;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Transactions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    [TestClass]
    public class ModeloEfTests
    {
        // El contexto DPI expone Proyecto y la columna idProyecto de Articulo.
        [TestMethod]
        [TestCategory("BD")]
        public void ContextoExponeProyecto()
        {
            using (var ctx = new DPIEntities())
            {
                Assert.IsTrue(ctx.Proyecto.Count() >= 0);
                ctx.Articulo.Select(a => a.idProyecto).Take(1).ToList();
            }
        }

        // El contexto Usuarios expone idEmpresa de AspNetUsers.
        [TestMethod]
        [TestCategory("BD")]
        public void UsuariosExponeIdEmpresa()
        {
            using (var ctx = new UsuariosEntities())
            {
                ctx.AspNetUsers.Select(u => u.idEmpresa).Take(1).ToList();
            }
        }

        // Parametros tiene como unica clave idProyecto (modelo conceptual y de almacen).
        [TestMethod]
        public void ParametrosTieneClaveIdProyecto()
        {
            using (var ctx = new DPIEntities())
            {
                var mw = ((IObjectContextAdapter)ctx).ObjectContext.MetadataWorkspace;
                foreach (var espacio in new[] { DataSpace.CSpace, DataSpace.SSpace })
                {
                    var tipo = mw.GetItems<EntityType>(espacio).Single(t => t.Name == "Parametros");
                    CollectionAssert.AreEqual(new[] { "idProyecto" }, tipo.KeyMembers.Select(k => k.Name).ToArray(), espacio.ToString());
                    Assert.IsFalse(tipo.Properties.Any(p => p.Name == "id"), espacio.ToString());
                }
            }
            Assert.IsNull(typeof(Parametros).GetProperty("id"));
        }

        // Proyecto tiene las 8 columnas (actualizacionCompleta: marcador de Actualizar) y no tiene la propiedad cerrado.
        [TestMethod]
        public void ProyectoNoTieneCerrado()
        {
            using (var ctx = new DPIEntities())
            {
                var mw = ((IObjectContextAdapter)ctx).ObjectContext.MetadataWorkspace;
                var tipo = mw.GetItems<EntityType>(DataSpace.CSpace).Single(t => t.Name == "Proyecto");
                CollectionAssert.AreEquivalent(
                    new[] { "idProyecto", "nombre", "cliente", "elaborado", "aprobado", "fecha", "idUsuario", "actualizacionCompleta" },
                    tipo.Properties.Select(p => p.Name).ToArray());
                Assert.IsFalse(tipo.Properties.Any(p => p.Name == "cerrado"));
            }
            Assert.IsNull(typeof(Proyecto).GetProperty("cerrado"));
        }

        // Todas las entidades por proyecto implementan IDeProyecto.
        [TestMethod]
        public void EntidadesImplementanIDeProyecto()
        {
            var tipos = new[] { typeof(Articulo), typeof(Pedido), typeof(RowData), typeof(Parametros),
                typeof(CalcIncidenciaConjunta), typeof(IndicadoresRelMixtas), typeof(IndicadoresTop20),
                typeof(qArticulo), typeof(qRowData) };
            foreach (var t in tipos)
                Assert.IsTrue(typeof(IDeProyecto).IsAssignableFrom(t), t.Name);
        }

        // Ida y vuelta: inserta Proyecto + Articulo + RowData dentro de una transaccion sin Complete
        // (no deja datos), los lee y consulta las vistas q* filtrando por idProyecto.
        [TestMethod]
        [TestCategory("BD")]
        public void IdaYVueltaProyectoArticuloYVistas()
        {
            using (new TransactionScope())
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = "__test_modelo__", cliente = "test", fecha = DateTime.Now, idUsuario = "test" };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
                Assert.IsTrue(p.idProyecto > 0);

                ctx.Articulo.Add(new Articulo { idProyecto = p.idProyecto, codigo = "T1", descripcion = "prueba", peso = 1, ventas = 2, ordenes = 3, ubicacion = 0 });
                ctx.RowData.Add(new RowData { idProyecto = p.idProyecto, pedido = "P1", codProd = "T1", fecha = DateTime.Today, cantidad = 5 });
                ctx.SaveChanges();

                var art = ctx.Articulo.AsNoTracking().Single(a => a.idProyecto == p.idProyecto);
                Assert.AreEqual("T1", art.codigo);
                Assert.AreEqual(p.idProyecto, art.idProyecto);

                var qa = ctx.qArticulo.Where(a => a.idProyecto == p.idProyecto).ToList();
                Assert.AreEqual(1, qa.Count);
                Assert.AreEqual(art.id, qa[0].id);

                var qr = ctx.qRowData.Where(r => r.idProyecto == p.idProyecto).ToList();
                Assert.AreEqual(1, qr.Count);
                Assert.AreEqual("P1", qr[0].pedido);
            }

            using (var ctx = new DPIEntities())
            {
                Assert.IsFalse(ctx.Proyecto.Any(x => x.nombre == "__test_modelo__"));
            }
        }

        // RowData.pedido y RowData.codProd admiten 50 caracteres (como Articulo.codigo y Pedido.codigo)
        // en el modelo conceptual y en el de almacen, para RowData y para la vista qRowData.
        [TestMethod]
        public void RowData_PedidoYCodProd_TienenLongitud50()
        {
            using (var ctx = new DPIEntities())
            {
                var mw = ((IObjectContextAdapter)ctx).ObjectContext.MetadataWorkspace;
                foreach (var espacio in new[] { DataSpace.CSpace, DataSpace.SSpace })
                    foreach (var entidad in new[] { "RowData", "qRowData" })
                    {
                        var tipo = mw.GetItems<EntityType>(espacio).Single(t => t.Name == entidad);
                        foreach (var columna in new[] { "pedido", "codProd" })
                            Assert.AreEqual(50, tipo.Properties[columna].MaxLength, espacio + " " + entidad + "." + columna);
                    }
            }
        }

        // En la BD las columnas RowData.pedido y RowData.codProd son varchar(50) NOT NULL.
        [TestMethod]
        [TestCategory("BD")]
        public void RowData_PedidoYCodProd_Varchar50EnBD()
        {
            using (var ctx = new DPIEntities())
            {
                foreach (var columna in new[] { "pedido", "codProd" })
                {
                    var r = ctx.Database.SqlQuery<int>(
                        "SELECT CAST(c.max_length AS int) FROM sys.columns c WHERE c.object_id = OBJECT_ID('dbo.RowData') AND c.name = @p0 AND c.is_nullable = 0 AND TYPE_NAME(c.user_type_id) = 'varchar'",
                        columna).ToList();
                    Assert.AreEqual(1, r.Count, columna + " no existe o no es varchar NOT NULL");
                    Assert.AreEqual(50, r[0], columna);
                }
            }
        }

        // Ida y vuelta por EF de una fila de RowData con pedido y codProd de 50 caracteres
        // (transaccion sin Complete: no deja filas); el proyecto de prueba se borra en finally.
        [TestMethod]
        [TestCategory("BD")]
        public void RowData_CodigosDe50Caracteres_IdaYVuelta()
        {
            int idProyecto;
            using (var ctx = new DPIEntities())
            {
                var p = new Proyecto { nombre = "__corr__", cliente = "test", fecha = DateTime.Now, idUsuario = "u-test-corr" };
                ctx.Proyecto.Add(p);
                ctx.SaveChanges();
                idProyecto = p.idProyecto;
            }
            try
            {
                var pedido = new string('P', 49) + "Ñ";
                var codProd = "C" + new string('9', 48) + "Z";
                Assert.AreEqual(50, pedido.Length);
                Assert.AreEqual(50, codProd.Length);
                using (new TransactionScope())
                using (var ctx = new DPIEntities())
                {
                    ctx.RowData.Add(new RowData { idProyecto = idProyecto, pedido = pedido, codProd = codProd, fecha = DateTime.Today, cantidad = 3 });
                    ctx.SaveChanges();

                    var r = ctx.RowData.AsNoTracking().Single(x => x.idProyecto == idProyecto);
                    Assert.AreEqual(pedido, r.pedido);
                    Assert.AreEqual(codProd, r.codProd);
                    var q = ctx.qRowData.Where(x => x.idProyecto == idProyecto).ToList();
                    Assert.AreEqual(1, q.Count);
                    Assert.AreEqual(codProd, q[0].codProd);
                }
                using (var ctx = new DPIEntities())
                    Assert.IsFalse(ctx.RowData.Any(x => x.idProyecto == idProyecto), "La transaccion debia deshacerse");
            }
            finally
            {
                using (var ctx = new DPIEntities())
                    ctx.Database.ExecuteSqlCommand("EXEC dbo.sp_EliminarProyecto @p0", idProyecto);
            }
        }
    }
}
