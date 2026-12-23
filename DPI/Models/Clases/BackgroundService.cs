
using DPI;
using DPI.DAL.Repositorios;
using DPI.ViewModel;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DPI.Models.Clases
{
    public class GeneticAlgorithmService : BackgroundProcessBase<OptimizationStatus>
    {
        // Una instancia por proyecto (antes un singleton único para todo el servidor).
        private static readonly GestorProcesos<GeneticAlgorithmService> _procesos = new GestorProcesos<GeneticAlgorithmService>();

        public static GeneticAlgorithmService Para(int idProyecto)
        {
            return _procesos.Para(idProyecto, id => new GeneticAlgorithmService(id));
        }

        // Instancia del proyecto si existe, sin crearla (para ProyectoOcupado).
        internal static GeneticAlgorithmService Buscar(int idProyecto)
        {
            return _procesos.Buscar(idProyecto);
        }

        // Descarta la instancia del proyecto (al eliminarlo; sin proceso en curso).
        public static void Quitar(int idProyecto)
        {
            _procesos.Quitar(idProyecto);
        }

        public int IdProyecto { get; }

        private OptimizationStatus _lastOptimizationResult;
        private PauseTokenSource _pauseTokenSource = new PauseTokenSource();


        private GeneticAlgorithmService(int idProyecto)
        {
            IdProyecto = idProyecto;
        }

        //public static GeneticAlgorithmService Instance
        //{
        //    get
        //    {
        //        if (_instance == null)
        //        {
        //            lock (_lock)
        //            {
        //                if (_instance == null)
        //                {
        //                    _instance = new GeneticAlgorithmService();
        //                }
        //            }
        //        }
        //        return _instance;
        //    }
        //}

        protected override void InitializeStatus(string processId)
        {
            CurrentStatus = new OptimizationStatus
            {
                Id = processId,
                Status = "Iniciando",
                Progress = 0
            };
        }

        

        public void PauseOptimization()
        {
            _pauseTokenSource.Pause();
            CurrentStatus.IsPaused = true;

            int prog = CurrentProgress();
            // Unidad de trabajo propia del proyecto (no la del controlador, que se desecha con la petición).
            using (var db = new UnidadTrabajoDPI(IdProyecto))
            {
                this.ActualizarBD(db, CurrentStatus.MaxGlobalIDs);
            }
            UpdateStatus("Pausado", prog);
        }

        private void ActualizarBD(UnidadTrabajoDPI Db, List<int> maxValues)
        {
            List<Articulo> articulos = Db.ArticuloRepository.Get().Where(x => x.ventas > 0 && x.ordenes > 0).ToList();
            Dictionary<int, Articulo> articulosDict = articulos.ToDictionary(a => a.id);

            // Pausa antes de la primera generación (sin solución intermedia) o proyecto sin artículos: nada que guardar.
            if (maxValues == null) maxValues = new List<int>();

            decimal prg = 0;
            decimal inc = articulos.Count > 0 ? (decimal)100 / articulos.Count : 0;

            for (int i = 0; i < maxValues.Count; i++)
            {
                UpdateStatus("Guardando", (int)Math.Floor(prg));

                int articuloId = maxValues[i];
                if (articulosDict.TryGetValue(articuloId, out var articulo))
                {
                    articulo.ubicacion = i + 1;
                    Db.ArticuloRepository.Update(articulo);
                }
                prg = prg + inc;
            }

            Db.Save();
            //Actualiza las ubicaciones de las <= 0 y las distancias de las relaciones
            Db.ExecuteStoreCommand("EXEC sp_ActualizarUbicaciones @p0, @p1", Db.IdProyecto, articulos.Count);


        }



        public void ResumeOptimization()
        {
            _pauseTokenSource.Resume();
            CurrentStatus.IsPaused = false;
            UpdateStatus("Reanudado", CurrentProgress());
        }

        protected override void UpdateStatus(string status, int progress)
        {
            CurrentStatus.Status = status;
            CurrentStatus.Progress = progress;
        }

        protected override int CurrentProgress()
        {
            return CurrentStatus != null ? CurrentStatus.Progress : 0;
        }

        protected override bool IsCurrentProcess(string id)
        {
            return CurrentStatus?.Id == id;
        }

        /// <summary>
        /// Inicia la optimización del proyecto. Devuelve null si el servidor ya tiene el máximo de optimizaciones
        /// (LimiteOptimizaciones) o si el proyecto ya tiene una en curso. La plaza reservada se libera siempre al
        /// terminar, cancelar o fallar.
        /// </summary>
        public string StartOptimization(Parametros model)
        {
            if (!LimiteOptimizaciones.TryReservar(IdProyecto)) return null;

            string id = null;
            try
            {
                id = StartProcess(cancellationToken =>
                {
                    try
                    {
                        // Unidad de trabajo propia de esta ejecución, liberada al terminar.
                        using (var db = new UnidadTrabajoDPI(IdProyecto))
                        {
                            RunOptimization(model, db, cancellationToken);
                        }
                    }
                    finally
                    {
                        LimiteOptimizaciones.Liberar(IdProyecto);
                    }
                });
                return id;
            }
            finally
            {
                // No arrancó (ya había una en curso o StartProcess lanzó): se devuelve la plaza.
                if (id == null) LimiteOptimizaciones.Liberar(IdProyecto);
            }
        }




        //public string StartOptimization(Parametros model, UnidadTrabajoDPI db)
        //{
        //    lock (_lock)
        //    {
        //        if (_isRunning)
        //        {
        //            return null; // Retorna null si ya hay una optimización en curso
        //        }

        //        _isRunning = true;
        //        _lastOptimizationResult = null;

        //        var optimizationId = Guid.NewGuid().ToString();
        //        _currentOptimization = new OptimizationStatus { Id = optimizationId, Status = "Iniciando", Progress = 0 };

        //        _cancellationTokenSource = new CancellationTokenSource();
        //        _algorithmTask = Task.Run(() => RunOptimization(model, db, _cancellationTokenSource.Token));

        //        return optimizationId;
        //    }
        //}


        private List<string> GetArticleNames(List<Articulo> articulos, List<int> ids)
        {
            var articuloDict = articulos.ToDictionary(a => a.id, a => a.descripcion);
            var nombres = ids.Select(id =>
            {
                if (articuloDict.TryGetValue(id, out string nombre))
                {
                    return nombre;
                }
                return "Artículo no encontrado"; // O manejar de otra manera si el ID no existe
            }).ToList();

            return nombres;
        }

        private void ActualizarEstadoOptimizacion(string status, int progress, int generation, List<int> maxValues, List<Articulo> articulos)
        {
            if (CurrentStatus.IsPaused) return; // No actualizar si está pausado

            CurrentStatus.Progress = progress;
            CurrentStatus.CurrentGeneration = generation;

            
            CurrentStatus.MaxGlobalValues = GetArticleNames(articulos, maxValues);
            //CurrentStatus.Status = $"En progreso: {progress}% completado";
            //CurrentStatus.Status = $"{status}: {progress}% completado";
            CurrentStatus.Status = status;

            // Almacenar la solución global intermedia en cada actualización
            CurrentStatus.MaxGlobalIDs = maxValues;
        }

        




        private void RunOptimization(Parametros model, UnidadTrabajoDPI db, CancellationToken cancellationToken)
        {
            List<Articulo> result = null;
            try
            {
                // Inicializar el estado
                _lastOptimizationResult = null;
                UpdateStatus("En progreso", 0);

                List<Articulo> articulos = db.ArticuloRepository.Get().Where(x => x.ventas > 0 && x.ordenes > 0).ToList();
                //articulos = db.Context.Articulo.AsNoTracking().Where(x => x.ventas > 0 && x.ordenes > 0).ToList();
                List<IndicadoresRelMixtas> relaciones = db.IndicadoresRelMixtasRepository.Get().ToList();

                GeneticAlgorithm ga = new GeneticAlgorithm();
                result = ga.RunGeneticAlgorithm(
                    db,
                    articulos,
                    model.porVentas,
                    model.porPedidos,
                    model.porPeso,
                    model.corrVentas,
                    model.corrRelaciones,
                    relaciones,
                    (status, progress, generation, maxValues) =>
                    ActualizarEstadoOptimizacion(status, progress, generation, maxValues, articulos),
                    cancellationToken,
                    _pauseTokenSource,
                    model.porAlmacen,
                    model.nroIndividuos,
                    model.nroSimulaciones,
                    model.incluirSolInicial
                );

                UpdateStatus("En progreso", 100);
                //_currentOptimization.Progress = 100;
                CurrentStatus.Result = result;

            }
            catch (OperationCanceledException)
            {
                UpdateStatus("Optimización cancelada", CurrentProgress());
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error durante la optimización: {ex.Message}", CurrentProgress());
            }
            finally
            {
                // Poner al final las ubicaciones sin ventas o líneas
                if (result != null && result.Any())
                {
                    db.ExecuteStoreCommand("EXEC sp_ActualizarUbicaciones @p0, @p1", db.IdProyecto, result.Count);
                    UpdateStatus("Completado", 100);

                    _lastOptimizationResult = new OptimizationStatus
                    {
                        Status = "Completado",
                        Result = result
                    };

                }

            }
        }


        public OptimizationStatus GetOptimizationStatus()
        {
            return CurrentStatus;
            
        }

        public OptimizationStatus GetLastOptimizationResult()
        {
            return _lastOptimizationResult;
        }

        protected override void OnProcessStopped()
        {
            // Guardar el estado intermedio al detenerse
            if (CurrentStatus != null)
            {
                _lastOptimizationResult = new OptimizationStatus
                {
                    Id = CurrentStatus.Id,
                    Status = "Cancelado",
                    Progress = CurrentStatus.Progress,
                    MaxGlobalValues = CurrentStatus.MaxGlobalValues,
                    Result = CurrentStatus.Result // Solución global intermedia
                };
            }

            // Limpiar el estado actual
            CurrentStatus = null;


            _pauseTokenSource.Reset();

        }



    }

    public class OptimizationStatus
    {
        public string Id { get; set; }
        public string Status { get; set; }
        public int Progress { get; set; }
        public int CurrentGeneration { get; set; }
       
        public List<int> MaxGlobalIDs { get; set; }
        public List<string> MaxGlobalValues { get; set; }
        public List<Articulo> Result { get; set; }

        public bool IsPaused { get; set; }
        
    }

    
}
