using System.Collections.Generic;
using System.Linq;

namespace DPI.Servicios
{
    // Usuarios de la misma empresa que el usuario que ha iniciado sesion. La BD "Usuarios" guarda la empresa de cada usuario
    // en AspNetUsers.idEmpresa, que el modelo UsuariosEntities expone como AspNetUsers.idEmpresa. Se muestran los proyectos
    // de cualquiera de ellos, no solo los propios.
    public static class UsuariosDeLaEmpresa
    {
        // Pura: el usuario siempre cuenta, aunque no aparezca en la consulta (sin fila, o sin empresa), y sin repetidos.
        public static List<string> ConElPropioUsuario(IEnumerable<string> idsDeLaEmpresa, string idUsuario)
        {
            var r = (idsDeLaEmpresa ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            if (!string.IsNullOrEmpty(idUsuario) && !r.Contains(idUsuario)) r.Add(idUsuario);
            return r;
        }

        // Un proyecto es accesible si es del propio usuario o de alguien de su empresa (sin consultar la BD si es el propio).
        public static bool Pertenece(string idPropietario, string idUsuario)
        {
            if (string.IsNullOrEmpty(idPropietario)) return false;
            return idPropietario == idUsuario || Ids(idUsuario).Contains(idPropietario);
        }

        // Ids de todos los usuarios de la empresa del usuario dado (el propio incluido). Si no se puede saber su empresa, solo el
        // propio usuario: nunca se amplia la vista sin una empresa conocida.
        public static List<string> Ids(string idUsuario)
        {
            using (var db = new UsuariosEntities())
                return ConElPropioUsuario(IdsDeLaEmpresa(db.AspNetUsers, idUsuario), idUsuario);
        }

        // Consulta sobre cualquier origen de AspNetUsers (el contexto EF, o una lista en memoria en las pruebas).
        public static List<string> IdsDeLaEmpresa(IQueryable<AspNetUsers> usuarios, string idUsuario)
        {
            var idEmpresa = usuarios.Where(u => u.Id == idUsuario).Select(u => (int?)u.idEmpresa).FirstOrDefault();
            if (idEmpresa == null) return new List<string>();
            return usuarios.Where(u => u.idEmpresa == idEmpresa.Value).Select(u => u.Id).ToList();
        }
    }
}
