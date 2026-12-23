using System;
using System.Threading;
using System.Threading.Tasks;

namespace DPI.Models.Clases
{
    public abstract class BackgroundProcessBase<TStatus>
    {
        private bool _isRunning = false;
        private CancellationTokenSource _cancellationTokenSource;
        private Task _processTask;

        protected TStatus CurrentStatus { get; set; }

        // true mientras hay un proceso en marcha (incluido en pausa). Lo usa ProyectoOcupado.
        public bool EnCurso
        {
            get { lock (this) { return _isRunning; } }
        }

        public string StartProcess(Action<CancellationToken> processLogic)
        {
            lock (this)
            {
                if (_isRunning)
                {
                    return null; // Ya hay un proceso en curso
                }

                _isRunning = true;

                var processId = Guid.NewGuid().ToString();
                InitializeStatus(processId);

                _cancellationTokenSource = new CancellationTokenSource();
                _processTask = Task.Run(() => RunProcess(processLogic, _cancellationTokenSource.Token));

                return processId;
            }
        }

        private void RunProcess(Action<CancellationToken> processLogic, CancellationToken cancellationToken)
        {
            try
            {
                UpdateStatus("En progreso", 0);

                processLogic(cancellationToken);

                UpdateStatus("Completado", 100);
            }
            catch (OperationCanceledException)
            {
                UpdateStatus("Cancelado", CurrentProgress());
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error: {ex.Message}", CurrentProgress());
            }
            finally
            {
                lock (this)
                {
                    _isRunning = false;
                    _cancellationTokenSource.Dispose();
                    _cancellationTokenSource = null;
                    _processTask = null;
                }

                this.OnProcessStopped();
            }
        }

        protected abstract void InitializeStatus(string processId);
        protected abstract void UpdateStatus(string status, int progress);
        protected abstract int CurrentProgress();

        public TStatus GetCurrentStatus()
        {
            return CurrentStatus;
        }

        public void DetenerEjecucion(string id)
        {
            if (!_isRunning || !IsCurrentProcess(id))
            {
                throw new InvalidOperationException("No se encontró ningún proceso en curso con el ID proporcionado.");
            }

            _cancellationTokenSource?.Cancel();
            try
            {
                _processTask?.Wait();
            }
            catch (AggregateException ex)
            {
                foreach (var innerException in ex.InnerExceptions)
                {
                    Console.WriteLine(innerException.Message);
                }
            }
            finally
            {
                ResetProcessState();
                OnProcessStopped(); // Llamar a lógica adicional en clases derivadas
            }
        }

        protected virtual void OnProcessStopped()
        {
            // Método virtual para que las clases derivadas puedan agregar lógica adicional
        }

        private void ResetProcessState()
        {
            lock (this)
            {
                _isRunning = false;
                _cancellationTokenSource?.Dispose();
                _cancellationTokenSource = null;
                _processTask = null;
            }
        }

        protected abstract bool IsCurrentProcess(string id);
    }
}
