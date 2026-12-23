using System.Linq;
using DPI.Servicios;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    [TestClass]
    public class ServiciosTests
    {
        [TestMethod]
        public void ConElPropioUsuario_Nulo_DevuelveSoloElPropio()
        {
            CollectionAssert.AreEqual(new[] { "u1" }, UsuariosDeLaEmpresa.ConElPropioUsuario(null, "u1"));
        }

        [TestMethod]
        public void ConElPropioUsuario_QuitaVaciosYRepetidos()
        {
            CollectionAssert.AreEqual(new[] { "a", "b", "u1" },
                UsuariosDeLaEmpresa.ConElPropioUsuario(new[] { "a", "a", "", "b" }, "u1"));
        }

        [TestMethod]
        public void UsuarioSinEmpresa_IdsVacioYSeQuedaElPropio()
        {
            var usuarios = new[] { new AspNetUsers { Id = "otro", idEmpresa = 1 } }.AsQueryable();
            var ids = UsuariosDeLaEmpresa.IdsDeLaEmpresa(usuarios, "u1");
            Assert.AreEqual(0, ids.Count);
            CollectionAssert.AreEqual(new[] { "u1" }, UsuariosDeLaEmpresa.ConElPropioUsuario(ids, "u1"));
        }

        [TestMethod]
        public void IdsDeLaEmpresa_DevuelveLosDeLaMismaEmpresa()
        {
            var usuarios = new[]
            {
                new AspNetUsers { Id = "u1", idEmpresa = 1 },
                new AspNetUsers { Id = "u2", idEmpresa = 1 },
                new AspNetUsers { Id = "u3", idEmpresa = 2 }
            }.AsQueryable();
            CollectionAssert.AreEquivalent(new[] { "u1", "u2" }, UsuariosDeLaEmpresa.IdsDeLaEmpresa(usuarios, "u1"));
        }

        [TestMethod]
        public void Pertenece_ElPropio_SinConsultarBD()
        {
            Assert.IsTrue(UsuariosDeLaEmpresa.Pertenece("u1", "u1"));
        }

        [TestMethod]
        public void Pertenece_PropietarioNulo_EsFalso()
        {
            Assert.IsFalse(UsuariosDeLaEmpresa.Pertenece(null, "u1"));
        }

        [TestMethod]
        public void ParametrosPorDefecto_Crear()
        {
            var p = ParametrosPorDefecto.Crear(7);
            Assert.AreEqual(7, p.idProyecto);
            Assert.AreEqual(0.40m, p.porVentas);
            Assert.AreEqual(0.60m, p.porPedidos);
            Assert.AreEqual(0.00m, p.porPeso);
            Assert.AreEqual(99.70m, p.porCoincidencia);
            Assert.AreEqual(1000000, p.nroSimulaciones);
            Assert.AreEqual(1000, p.nroIndividuos);
            Assert.AreEqual(100.00m, p.porAlmacen);
            Assert.AreEqual(63, p.valorRelFuerte);
            Assert.AreEqual(30, p.corrVentas);
            Assert.AreEqual(100, p.corrRelaciones);
            Assert.IsTrue(p.incluirSolInicial);
        }

        [TestMethod]
        public void MenuProyecto_Nivel()
        {
            Assert.AreEqual(0, MenuProyecto.Nivel(false, true, true));
            Assert.AreEqual(1, MenuProyecto.Nivel(true, false, false));
            Assert.AreEqual(2, MenuProyecto.Nivel(true, true, false));
            Assert.AreEqual(3, MenuProyecto.Nivel(true, true, true));
            Assert.AreEqual(1, MenuProyecto.Nivel(true, false, true));
        }
    }
}
