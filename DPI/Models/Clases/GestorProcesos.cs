using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Configuration;

namespace DPI.Models.Clases
{
    /// <summary>
    /// Una instancia de servicio por proyecto (sustituye a los singleton .Instance): un proceso a la vez por proyecto
    /// y varios proyectos en paralelo.
    /// </summary>
    public class GestorProcesos<T> where T : class
    {
        private readonly ConcurrentDictionary<int, T> _procesos = new ConcurrentDictionary<int, T>();

        // Devuelve la instancia del proyecto, creándola con la fábrica la primera vez.
        public T Para(int idProyecto, Func<int, T> fabrica)
        {
            return _procesos.GetOrAdd(idProyecto, fabrica);
        }

        // La instancia del proyecto si ya existe, o null (no la crea).
        public T Buscar(int idProyecto)
        {
            T valor;
            return _procesos.TryGetValue(idProyecto, out valor) ? valor : null;
        }

        public bool Existe(int idProyecto)
        {
            return _procesos.ContainsKey(idProyecto);
        }

        public void Quitar(int idProyecto)
        {
            T valor;
            _procesos.TryRemove(idProyecto, out valor);
        }
    }

    /// <summary>
    /// Máximo de optimizaciones simultáneas en el servidor (appSetting DPI.MaxOptimizaciones, por defecto 2).
    /// Sin cola: si está lleno, TryReservar devuelve false y el controlador rechaza con mensaje.
    /// Cada reserva se libera siempre (finally) al terminar, cancelar o fallar la optimización.
    /// </summary>
    public static class LimiteOptimizaciones
    {
        private const int MaximoPorDefecto = 2;
        private static readonly object _lock = new object();
        private static readonly HashSet<int> _reservados = new HashSet<int>();

        public static int Maximo
        {
            get
            {
                int max;
                return int.TryParse(ConfigurationManager.AppSettings["DPI.MaxOptimizaciones"], out max) && max > 0
                    ? max : MaximoPorDefecto;
            }
        }

        // true si se ha reservado plaza para el proyecto; false si el servidor está lleno o el proyecto ya tenía plaza.
        public static bool TryReservar(int idProyecto)
        {
            lock (_lock)
            {
                if (_reservados.Contains(idProyecto) || _reservados.Count >= Maximo) return false;
                _reservados.Add(idProyecto);
                return true;
            }
        }

        public static void Liberar(int idProyecto)
        {
            lock (_lock)
            {
                _reservados.Remove(idProyecto);
            }
        }
    }
}
