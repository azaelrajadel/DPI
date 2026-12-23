using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Linq.Expressions;

namespace DPI.DAL.Repositorios
{
    public class RepositorioGenerico<TEntity> where TEntity : class
    {
        
            protected readonly DPIEntities Contexto;
            private readonly DbSet<TEntity> dbSet;
            private readonly Expression<Func<TEntity, bool>> filtroBase;

            /// <param name="contexto">Contexto EF (si es null se crea uno)</param>
            /// <param name="filtroBase">Filtro que se aplica a toda lectura (p. ej. idProyecto == proyecto activo); null = sin filtro</param>
            public RepositorioGenerico(DPIEntities contexto = null, Expression<Func<TEntity, bool>> filtroBase = null)
            {
                if (contexto == null)
                    contexto = new DPIEntities();

                Contexto = contexto;
                dbSet = contexto.Set<TEntity>();
                this.filtroBase = filtroBase;
            }

            /// <summary>
            /// Consulta (sin ejecutar) de la entidad con el filtro base aplicado. Útil para Any/Count/Take en el servidor.
            /// </summary>
            public IQueryable<TEntity> Consulta()
            {
                return filtroBase == null ? (IQueryable<TEntity>)dbSet : dbSet.Where(filtroBase);
            }

            /// <summary>
            /// Verifica si existe un registro con ese id en la entidad (respetando el filtro base)
            /// </summary>
            /// <param name="id">Id del registro</param>
            /// <returns>True - Si existe un registro con el id, False - Si no existe un registro con el id</returns>
            public bool Existe(int id)
            {
                if (filtroBase == null)
                    return dbSet.Find(id) != null;
                return Consulta().Any(PorClave(id));
            }

            /// <summary>
            /// Predicado "clave == id" para entidades con clave simple. Con clave compuesta (p. ej. CalcIncidenciaConjunta)
            /// lanza ArgumentException, igual que hacía dbSet.Find con un solo valor.
            /// </summary>
            private Expression<Func<TEntity, bool>> PorClave(object id)
            {
                if (Claves().Length != 1)
                    throw new ArgumentException("La entidad " + typeof(TEntity).Name + " tiene clave compuesta: no se puede buscar por un solo id.");
                return PorValoresDeClave(new[] { id });
            }

            private System.Reflection.PropertyInfo[] Claves()
            {
                return ((IObjectContextAdapter)Contexto).ObjectContext.CreateObjectSet<TEntity>().EntitySet.ElementType.KeyMembers
                    .Select(k => typeof(TEntity).GetProperty(k.Name)).ToArray();
            }

            /// <summary>
            /// Predicado "clave1 == v1 && clave2 == v2 ..." (sirve también para claves compuestas).
            /// </summary>
            private Expression<Func<TEntity, bool>> PorValoresDeClave(object[] valores)
            {
                var claves = Claves();
                var e = Expression.Parameter(typeof(TEntity), "e");
                Expression cuerpo = null;
                for (int i = 0; i < claves.Length; i++)
                {
                    var valor = new Caja { Valor = Convert.ChangeType(valores[i], claves[i].PropertyType) };
                    // El valor va en un campo de un objeto (no como constante) para que EF lo envíe como parámetro SQL.
                    var igual = Expression.Equal(
                        Expression.Property(e, claves[i]),
                        Expression.Convert(Expression.Field(Expression.Constant(valor), "Valor"), claves[i].PropertyType));
                    cuerpo = cuerpo == null ? igual : Expression.AndAlso(cuerpo, igual);
                }
                return Expression.Lambda<Func<TEntity, bool>>(cuerpo, e);
            }

            /// <summary>
            /// Una entidad desconectada (p. ej. un modelo enviado por el cliente) que se va a adjuntar para modificarla o
            /// borrarla debe corresponder, por su clave, a una fila visible con el filtro base. Sus valores (incluido
            /// idProyecto) los decide el cliente, así que se comprueba contra la BD. Si no, InvalidOperationException.
            /// Las entidades ya seguidas por el contexto se validan en UnidadTrabajoDPI.Save() (valores original y actual).
            /// </summary>
            private void ComprobarQueEsVisible(TEntity entidad)
            {
                if (filtroBase == null || Contexto.Entry(entidad).State != EntityState.Detached)
                    return;
                var valores = Claves().Select(c => c.GetValue(entidad)).ToArray();
                if (!Consulta().Any(PorValoresDeClave(valores)))
                    throw new InvalidOperationException("La entidad " + typeof(TEntity).Name + " no existe en el proyecto activo (entidad de otro proyecto).");
            }

            private class Caja { public object Valor; }

            public virtual IEnumerable<TEntity> Get(
                Expression<Func<TEntity, bool>> filter = null,
                Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> orderBy = null,
                string includeProperties = "")
            {
                IQueryable<TEntity> query = Consulta();

                if (filter != null)
                {
                    query = query.Where(filter);
                }

                foreach (var includeProperty in includeProperties.Split
                    (new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    query = query.Include(includeProperty);
                }

                if (orderBy != null)
                {
                    return orderBy(query).ToList();
                }
                else
                {
                    return query.ToList();
                }
            }

        

        public virtual TEntity GetByID(object id)
            {
                if (filtroBase == null)
                    return dbSet.Find(id);
                return Consulta().FirstOrDefault(PorClave(id));
            }

            public TEntity GetEntity(Expression<Func<TEntity, bool>> filtro)
            {
                return Consulta().FirstOrDefault(filtro);
            }

            public virtual void Insert(TEntity entity)
            {
                dbSet.Add(entity);
            }

            public virtual void Insert(IEnumerable<TEntity> entitiesToInsert)
            {
                dbSet.AddRange(entitiesToInsert);
            }

        public virtual void Delete(object id)
            {
                // Id inexistente o de otro proyecto: error claro (antes, ArgumentNullException desde Entry(null)).
                TEntity entityToDelete = GetByID(id);
                if (entityToDelete == null)
                    throw new InvalidOperationException("No existe " + typeof(TEntity).Name + " con id " + id + " en el proyecto activo.");
                Delete(entityToDelete);
            }

            public virtual void Delete(TEntity entityToDelete)
            {
                ComprobarQueEsVisible(entityToDelete);
                if (Contexto.Entry(entityToDelete).State == EntityState.Detached)
                {
                    dbSet.Attach(entityToDelete);
                }
                dbSet.Remove(entityToDelete);
            }

            public virtual void Delete(IEnumerable<TEntity> entitiesToDelete)
            {
                dbSet.RemoveRange(entitiesToDelete);
            }

            public virtual void Update(TEntity entityToUpdate)
            {
                ComprobarQueEsVisible(entityToUpdate);
                dbSet.Attach(entityToUpdate);
                Contexto.Entry(entityToUpdate).State = EntityState.Modified;
            }
            /// <summary>
            /// Recarga los datos de la entidad
            /// </summary>
            /// <param name="entidad">Entidad que se va a recargar</param>
            public void Recargar(TEntity entidad)
                {
                Contexto.Entry(entidad).Reload();
            }

            /// <summary>
            /// Recarga los datos de la propiedad de navegación de la entidad
            /// </summary>
            /// <typeparam name="TElemento"></typeparam>
            /// <param name="entidad">Entidad que tiene la propiedad</param>
            /// <param name="propiedadNavegacion">Propiedad de navegación que se va a recargar</param>
            public void RecargarPropiedadNavegacion<TElemento>(TEntity entidad, Expression<Func<TEntity, ICollection<TElemento>>> propiedadNavegacion)
                where TElemento : class
            {
                Contexto.Entry(entidad).Collection<TElemento>(propiedadNavegacion).Query();
            }
        }
    
}