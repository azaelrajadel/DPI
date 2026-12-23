using Microsoft.Owin;
using Owin;

[assembly: OwinStartupAttribute(typeof(DPI.Startup))]
namespace DPI
{
    public partial class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            ConfigureAuth(app);
        }
    }
}
