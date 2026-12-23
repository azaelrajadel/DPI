using DPI;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.Entity;
using System.Dynamic;
using System.Linq;
using System.Linq.Expressions;
using System.Web;


namespace DPI.DAL.Repositorios
{
    public class UnidadTrabajoDPI : IDisposable //instanciar esta clase en los controladores y usarla
    {
        private readonly DPIEntities _context = new DPIEntities();
        /// <summary>
        /// ADVERTENCIA: el contexto EF sin filtro de proyecto. Lo que se lea o guarde por aquí (incluido
        /// Context.SaveChanges) se salta el filtro por idProyecto y el sellado/comprobación de Save(). Usar solo
        /// para infraestructura (hoy: cerrar la conexión en RowDataController); los datos, por los *Repository.
        /// </summary>
        public DPIEntities Context => _context;

        private bool _disposed = false;

        /// <summary>
        /// Proyecto al que se limita la unidad: todos los repositorios leen solo sus filas y Save() sella con él
        /// las entidades IDeProyecto nuevas. Debe venir de la sesión validada, nunca del cliente.
        /// </summary>
        public int IdProyecto { get; }

        public UnidadTrabajoDPI(int idProyecto)
        {
            IdProyecto = idProyecto;
        }

        /// <summary>
        /// Filtro e => e.idProyecto == IdProyecto. Se construye a mano (y no con una restricción genérica a IDeProyecto)
        /// porque LINQ to Entities no admite acceder a la propiedad a través de la interfaz. IdProyecto se lee de
        /// this, de modo que EF lo envía como parámetro SQL.
        /// </summary>
        private Expression<Func<T, bool>> FiltroProyecto<T>() where T : class, IDeProyecto
        {
            var e = Expression.Parameter(typeof(T), "e");
            var cuerpo = Expression.Equal(
                Expression.Property(e, typeof(T).GetProperty(nameof(IDeProyecto.idProyecto))),
                Expression.Property(Expression.Constant(this), nameof(IdProyecto)));
            return Expression.Lambda<Func<T, bool>>(cuerpo, e);
        }

        private RepositorioGenerico<Articulo> _articuloRepository;
        public RepositorioGenerico<Articulo> ArticuloRepository
        {
            get
            {

                if (this._articuloRepository == null)
                {
                    this._articuloRepository = new RepositorioGenerico<Articulo>(_context, FiltroProyecto<Articulo>());
                }
                return _articuloRepository;
            }
        }

        private RepositorioGenerico<Pedido> _pedidoRepository;
        public RepositorioGenerico<Pedido> PedidoRepository
        {
            get
            {

                if (this._pedidoRepository == null)
                {
                    this._pedidoRepository = new RepositorioGenerico<Pedido>(_context, FiltroProyecto<Pedido>());
                }
                return _pedidoRepository;
            }
        }

        private RepositorioGenerico<RowData> _rowDataRepository;
        public RepositorioGenerico<RowData> RowDataRepository
        {
            get
            {

                if (this._rowDataRepository == null)
                {
                    this._rowDataRepository = new RepositorioGenerico<RowData>(_context, FiltroProyecto<RowData>());
                }
                return _rowDataRepository;
            }
        }

        private RepositorioGenerico<qArticulo> _qArticuloRepository;
        public RepositorioGenerico<qArticulo> qArticuloRepository
        {
            get
            {

                if (this._qArticuloRepository == null)
                {
                    this._qArticuloRepository = new RepositorioGenerico<qArticulo>(_context, FiltroProyecto<qArticulo>());
                }
                return _qArticuloRepository;
            }
        }

        private RepositorioGenerico<qRowData> _qrowDataRepository;
        public RepositorioGenerico<qRowData> qRowDataRepository
        {
            get
            {

                if (this._qrowDataRepository == null)
                {
                    this._qrowDataRepository = new RepositorioGenerico<qRowData>(_context, FiltroProyecto<qRowData>());
                }
                return _qrowDataRepository;
            }
        }

        private RepositorioGenerico<Parametros> _parametrosRepository;
        public RepositorioGenerico<Parametros> ParametrosRepository
        {
            get
            {

                if (this._parametrosRepository == null)
                {
                    this._parametrosRepository = new RepositorioGenerico<Parametros>(_context, FiltroProyecto<Parametros>());
                }
                return _parametrosRepository;
            }
        }

        private RepositorioGenerico<CalcIncidenciaConjunta> _calcIncidenciaConjuntaRepository;
        public RepositorioGenerico<CalcIncidenciaConjunta> CalcIncidenciaConjuntaRepository
        {
            get
            {

                if (this._calcIncidenciaConjuntaRepository == null)
                {
                    this._calcIncidenciaConjuntaRepository = new RepositorioGenerico<CalcIncidenciaConjunta>(_context, FiltroProyecto<CalcIncidenciaConjunta>());
                }
                return _calcIncidenciaConjuntaRepository;
            }
        }

        private RepositorioGenerico<IndicadoresTop20> _indicadoresTop20Repository;
        public RepositorioGenerico<IndicadoresTop20> IndicadoresTop20Repository
        {
            get
            {

                if (this._indicadoresTop20Repository == null)
                {
                    this._indicadoresTop20Repository = new RepositorioGenerico<IndicadoresTop20>(_context, FiltroProyecto<IndicadoresTop20>());
                }
                return _indicadoresTop20Repository;
            }
        }

        private RepositorioGenerico<IndicadoresRelMixtas> _indicadoresRelMixtasRepository;
        public RepositorioGenerico<IndicadoresRelMixtas> IndicadoresRelMixtasRepository
        {
            get
            {

                if (this._indicadoresRelMixtasRepository == null)
                {
                    this._indicadoresRelMixtasRepository = new RepositorioGenerico<IndicadoresRelMixtas>(_context, FiltroProyecto<IndicadoresRelMixtas>());
                }
                return _indicadoresRelMixtasRepository;
            }
        }

        public void Save()
        {
            // Todo se comprueba ANTES de SaveChanges: si una entidad no es del proyecto no se guarda nada.
            const string prop = nameof(IDeProyecto.idProyecto);
            foreach (var entrada in _context.ChangeTracker.Entries().Where(x => x.Entity is IDeProyecto).ToList())
            {
                switch (entrada.State)
                {
                    case EntityState.Added:
                        // Sella las nuevas con el proyecto de la unidad; un idProyecto ajeno explícito es un error.
                        int nuevo = (int)entrada.Property(prop).CurrentValue;
                        if (nuevo != 0 && nuevo != IdProyecto)
                            throw EntidadDeOtroProyecto(entrada.Entity);
                        entrada.Property(prop).CurrentValue = IdProyecto;
                        break;
                    case EntityState.Modified:
                    case EntityState.Deleted:
                        // Original: el leído de BD (o, si se adjuntó, el comprobado contra BD en RepositorioGenerico).
                        // Actual: impide mover una entidad existente a otro proyecto.
                        if ((int)entrada.OriginalValues[prop] != IdProyecto ||
                            (entrada.State == EntityState.Modified && (int)entrada.CurrentValues[prop] != IdProyecto))
                            throw EntidadDeOtroProyecto(entrada.Entity);
                        break;
                }
            }
            _context.SaveChanges();
        }

        private InvalidOperationException EntidadDeOtroProyecto(object entidad)
        {
            return new InvalidOperationException("Entidad de otro proyecto: " + entidad.GetType().Name +
                " no pertenece al proyecto " + IdProyecto + ". No se ha guardado ningún cambio.");
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!this._disposed)
            {
                if (disposing)
                {
                    _context.Dispose();
                }
            }
            this._disposed = true;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        // Solo para procedimientos que reciben el idProyecto como parámetro (p.ej. sp_ActualizarUbicaciones @p0 = IdProyecto).
        public void ExecuteStoreCommand(string comando, params object[] args)
        {
            try
            {
                Context.Database.ExecuteSqlCommand(comando, args);
            }
            catch (Exception e)
            {
                throw new Exception(e.Message);
            }
        }

        public void AutoDetectChangesEnabled(bool tmp)
        {
            Context.Configuration.AutoDetectChangesEnabled = tmp;
        }

        public void ValidateOnSaveEnabled(bool tmp)
        {
            Context.Configuration.ValidateOnSaveEnabled = tmp;
        }
    }
}