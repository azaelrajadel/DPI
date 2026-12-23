using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DPI.Tests
{
    [TestClass]
    public class PruebaEntornoTests
    {
        // Comprueba la tuberia de pruebas: el ensamblado DPI referenciado carga.
        [TestMethod]
        public void EnsambladoDpiCarga()
        {
            var ensamblado = typeof(MvcApplication).Assembly;
            Assert.AreEqual("DPI", ensamblado.GetName().Name);
        }
    }
}
