# Informe Tarea 6: ProyectoSesion, filtro [ProyectoActivo], DAL por proyecto

Status: DONE_WITH_CONCERNS (las preocupaciones son para las Tareas 8/9; nada bloquea).

## Que se hizo

### DAL
- `DPI\DAL\Repositorios\RepositorioGenerico.cs`
  - Constructor `RepositorioGenerico(DPIEntities contexto = null, Expression<Func<TEntity,bool>> filtroBase = null)`.
  - Nuevo `IQueryable<TEntity> Consulta()` = dbSet con el filtro base (para Any/Count/Take en servidor).
  - `Get(...)`, `GetEntity(...)` parten de `Consulta()`.
  - `Existe(int id)` y `GetByID(object id)`: sin filtro base siguen usando `dbSet.Find` (comportamiento previo);
    con filtro base hacen `Consulta().Any/FirstOrDefault(clave == id)`. El predicado de clave se construye desde los
    metadatos EF (`KeyMembers`), con el valor en un objeto (no constante) para que vaya como parametro SQL.
    Entidades con clave distinta de `id`: Parametros (clave `idProyecto`) funciona igual que Find; CalcIncidenciaConjunta
    (clave compuesta) lanza `ArgumentException` (Find(int) ya fallaba). Ningun codigo actual llama Existe/GetByID
    (grep sin resultados), asi que no hay cambio de comportamiento observable.
  - `Delete(object id)` usa `GetByID` (filtrado): no se puede borrar por id una fila de otro proyecto.
  - `Insert` NO toca `idProyecto` (lo sella `Save()`), segun ruling del controlador.
- `DPI\DAL\Repositorios\UnidadTrabajoDPI.cs`
  - Eliminado el constructor sin parametros; `UnidadTrabajoDPI(int idProyecto)` y propiedad `int IdProyecto { get; }`.
  - Los 9 repositorios (Articulo, Pedido, RowData, qArticulo, qRowData, Parametros, CalcIncidenciaConjunta,
    IndicadoresTop20, IndicadoresRelMixtas) reciben `FiltroProyecto<T>()` = `e => e.idProyecto == this.IdProyecto`,
    construido con Expression a mano (LINQ to Entities no admite la propiedad via interfaz).
  - `Save()` asigna `idProyecto = IdProyecto` (via `entry.Property(...).CurrentValue`, valido aun con
    AutoDetectChanges desactivado) a toda entidad `IDeProyecto` en estado `Added`, y luego `SaveChanges()`.
  - Los metodos SQL directos (`ExecuteStoreCommand`, `SqlQuery`, `CollectionFromSql`) no cambian de firma: los
    llamadores usaran `Db.IdProyecto` como parametro en las Tareas 8/9 (ver "Pendientes").

### Sesion, menu y filtro
- `DPI\Servicios\ProyectoSesion.cs` (nuevo): `IdProyecto(s)` (int>0 o null; null si la sesion es null),
  `IdUsuario(s)`, `Abrir(s, p, opMenu)` (idProyecto, proyecto = p.nombre como en Dimodu, opMenu),
  `Cerrar(s)` (idProyecto=null, proyecto=null, opMenu=0). Decision: `Cerrar` NO borra `idUsuario` (cerrar proyecto no
  es cerrar sesion; el filtro y Proyecto/Index lo necesitan despues).
- `DPI\Servicios\MenuProyecto.cs`: `Calcular(UnidadTrabajoDPI db)` = `Nivel(true, CalcIncidencia.Consulta().Any(),
  Articulo.Consulta().Any(a => a.ubicacion > 0))` (EXISTS en servidor, sin traer filas).
- `DPI\Filters\ProyectoActivoAttribute.cs` (nuevo, NO aplicado a ningun controlador): lee idProyecto/idUsuario de
  sesion; si falta alguno, o el proyecto no existe en BD (`AsNoTracking`), o no `UsuariosDeLaEmpresa.Pertenece` ->
  `ProyectoSesion.Cerrar` y redirige a `Proyecto/Index` (`RedirectToRouteResult`), o en AJAX `JsonResult`
  (AllowGet) con `ProjectActionResult{Success=false, ActionMessage="Seleccione un proyecto"}`. Si es valido pone
  `ViewBag.idProyecto`.
- `DPI\DPI.csproj`: Compile de `Servicios\ProyectoSesion.cs` y `Filters\ProyectoActivoAttribute.cs`.

### Parches minimos para que la web compile (lista para Tareas 8/9)
| Archivo:linea | Parche |
|---|---|
| Controllers\PlantillaController.cs:15-17 | `Db` perezosa por peticion: `_db ?? (_db = new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session) ?? 0))` (la heredan Articulo y RowData) |
| Controllers\ParametrosController.cs:17-19 | idem |
| Controllers\WarehouseController.cs:28-30 | idem. OJO: el controlador tiene `[SessionState(SessionStateBehavior.Disabled)]` (linea 23) -> `Session` es null -> IdProyecto siempre 0 (no ve datos). La Tarea 9 debe pasar a `ReadOnly` (o leer el proyecto de otra forma) |
| Controllers\ParametrosController.cs:47, WarehouseController.cs:125 | `new Indicadores(Db.IdProyecto)` |
| Models\Clases\clsIndicadores.cs:13-18 | `Db` ahora se crea en el constructor `Indicadores(int idProyecto)` |
| Models\Clases\clsRelacionAnalyzer.cs:13,21-23 | constructor `RelacionAnalyzer(articulos, umbral, int idProyecto)` crea su `Db` |
| Controllers\RowDataController.cs:269, clsIndicadores.cs:42,71 | pasan `Db.IdProyecto` a `RelacionAnalyzer` |

No hizo falta ningun valor provisional 0 con `// TODO T8` en clases de servicio: `BackgroundService`
(GeneticAlgorithmService), `AG_K-esimo`, `clsIS_Articulo`, `clsIS_Rowdata`, validators no crean `UnidadTrabajoDPI`
ni `RepositorioGenerico` (reciben la unidad del controlador o usan `SqlConnection` directo). Los `_bak_accesos\*.cs`
no se compilan (no estan en el csproj) y no se tocaron.

## Pruebas (DPI.Tests\DalTests.cs, 10 nuevas; csproj de pruebas: Compile + refs System.Web, System.Web.Mvc 5.2.4, Microsoft.CSharp)
BD (crean proyectos `__test_t6__` y los borran con `sp_EliminarProyecto` en finally):
Get_SoloDevuelveLosDelProyecto (incluye Get con filtro adicional, Consulta() y vista qArticulo),
Insert_SinIdProyecto_SaveLoSella, Existe_YGetByID_DeOtroProyecto_NoLoVe (y GetEntity), MenuProyecto_Calcular_PorProyecto
(p1 con calculo y ubicacion -> 3; p2 solo articulo -> 1), Filtro_ProyectoBorrado_RedirigeYCierraSesion (foco 5),
Filtro_ProyectoBorrado_Ajax_DevuelveJson, Filtro_ProyectoAjeno_Redirige, Filtro_ProyectoPropio_DejaPasarYPoneViewBag.
Sin BD: ProyectoSesion_AbrirYCerrar, Filtro_SinProyectoEnSesion_Redirige.
Dobles a mano: SesionFalsa (HttpSessionStateBase), PeticionFalsa (Headers/indexer para IsAjaxRequest),
HttpContextFalso, ControladorFalso; `ActionExecutingContext` con ctor vacio.

### RED
1. `MSBuild DPI.sln` con solo las pruebas: `DalTests.cs(9,11): error CS0234: ... 'Filters' no existe en el espacio de nombres 'DPI'`.
2. Mutacion tras implementar (FiltroProyecto devolviendo null y Save sin sellar, revertida despues):
   `vstest /TestCaseFilter:FullyQualifiedName~DalTests` -> Con error: Get_SoloDevuelveLosDelProyecto, Insert_SinIdProyecto_SaveLoSella,
   Existe_YGetByID_DeOtroProyecto_NoLoVe, MenuProyecto_Calcular_PorProyecto; Correcto: 6 de 10.

### GREEN
- `MSBuild DPI\DPI.csproj -nologo -v:m` y `MSBuild DPI.sln -nologo -v:m`: sin errores (`DPI -> ...\DPI.dll`, `DPI.Tests -> ...\DPI.Tests.dll`);
  ningun aviso en los archivos tocados.
- `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll`: `Pruebas totales: 25  Correcto: 25` (15 previas + 10 nuevas).
- BD limpia tras las pruebas: `sqlcmd ... SELECT COUNT(*)` Proyecto=0, Articulo=0, CalcIncidenciaConjunta=0, RowData=0, Parametros=0.

## Archivos tocados
Nuevos: DPI\Servicios\ProyectoSesion.cs, DPI\Filters\ProyectoActivoAttribute.cs, DPI.Tests\DalTests.cs.
Modificados: DPI\DAL\Repositorios\RepositorioGenerico.cs, DPI\DAL\Repositorios\UnidadTrabajoDPI.cs, DPI\Servicios\MenuProyecto.cs,
DPI\DPI.csproj, DPI.Tests\DPI.Tests.csproj, DPI\Controllers\PlantillaController.cs, ParametrosController.cs, WarehouseController.cs,
RowDataController.cs, DPI\Models\Clases\clsIndicadores.cs, clsRelacionAnalyzer.cs. Todos UTF-8 con BOM.

## Autorrevision / Pendientes para Tareas 8/9
- Las llamadas SQL directas siguen sin `@idProyecto` y fallaran en ejecucion contra los SP nuevos (eso ya era asi
  desde la Tarea 3): BackgroundService.cs:94 y :250 (`EXEC sp_ActualizarUbicaciones @p0` -> necesita `@idProyecto`),
  ArticuloController.cs:199, RowDataController.cs:221, WarehouseController.cs:60 (`TransfRowDataToPedidos`), y las
  `SqlConnection` de ArticuloController/RowDataController/WarehouseController/clsIndicadores/clsIS_*. Usar `Db.IdProyecto`.
- WarehouseController con sesion deshabilitada (ver tabla).
- GeneticAlgorithmService recibe el `Db` del controlador y lo usa en segundo plano: por eso NO se anadio Dispose de
  `_db` en los controladores (comportamiento previo: nunca se liberaba). La Tarea 8 deberia crear su propia
  `UnidadTrabajoDPI(idProyecto)` para el proceso.
- Sugerencia (no implementada, YAGNI): `Save()` podria rechazar entidades `IDeProyecto` Modified/Deleted con otro
  `idProyecto` (p. ej. `Update` de un modelo enviado por el cliente). Hoy `Update` adjunta sin comprobar; la Tarea 9
  (Parametros.Guardar) debe actualizar la fila leida del proyecto, no el modelo posteado.

## Fix round 1

### Cambios
- IMPORTANT (escrituras acotadas al proyecto):
  - `UnidadTrabajoDPI.Save()`: antes de `SaveChanges` recorre las entradas `IDeProyecto`. Si están en estado Modified o
    Deleted, lanza `InvalidOperationException("Entidad de otro proyecto: ... No se ha guardado ningún cambio.")` cuando
    `OriginalValues[idProyecto] != IdProyecto`. Si están en Modified, también lanza cuando
    `CurrentValues[idProyecto] != IdProyecto`, lo que impide mover una entidad existente a otro proyecto. Como todo se
    comprueba antes de guardar, no hay guardado parcial.
  - `RepositorioGenerico.Update(entity)` y `Delete(entity)`: si la entidad está desconectada (un modelo posteado) y el
    repositorio tiene filtro base, se comprueba **en BD** que su clave existe dentro del filtro
    (`Consulta().Any(clave == valores)`; vale también para claves compuestas). Si no existe, lanza
    `InvalidOperationException`.
    Motivo: tras Attach, los `OriginalValues` son los que envía el cliente. Para Articulo, `idProyecto` no es clave, así
    que un POST con id de P2 e `idProyecto=P1` pasaría la comprobación de Save y EF haría `UPDATE ... WHERE id=` sobre
    la fila de P2. Las entidades ya seguidas por el contexto (leídas por la unidad, como en BackgroundService y AG) no
    hacen consulta extra.
- MINOR 1: en estado Added, si `idProyecto` es distinto de 0 y de `IdProyecto`, se lanza. Si es 0, se sella como antes,
  y la prueba de sellado no cambia.
- MINOR 2: `Delete(object id)` con id inexistente o de otro proyecto lanza `InvalidOperationException("No existe
  <Entidad> con id N en el proyecto activo.")`. Elegí lanzar, en vez de no hacer nada, porque mantiene que antes también
  fallaba y no oculta errores.
- MINOR 3: `UnidadTrabajoDPI.Context` lleva un comentario de ADVERTENCIA: se salta el filtro y el sellado. Comprobado con
  `grep -rn "Context\b" Controllers Models Servicios`: el único uso es `RowDataController.cs:296`
  `Db.Context.Database.Connection.Close()`, que solo cierra la conexión.
- Nota para la Tarea 9: `ParametrosController.Guardar` usa `clsIndicadores.cs:88` `Update(param)` con el modelo
  posteado. Ahora solo funciona si `param.idProyecto` es el proyecto activo. Si el formulario no envía `idProyecto` (0),
  lanzará. La Tarea 9 debe actualizar la fila leída del proyecto.

### Pruebas nuevas (DalTests.cs, todas de BD)
- `Update_ParametrosDeOtroProyecto_LanzaYNoModifica` (a)
- `Update_ArticuloDeOtroProyecto_LanzaYNoModifica` (a): con idProyecto=P2 y "disfrazado" con idProyecto=P1; relee con
  otro contexto.
- `Delete_DeOtroProyecto_LanzaYLaFilaSigue` (b): Delete(entity) y Delete(id).
- `Update_YDelete_DelPropioProyecto_Funcionan` (c): entidad leída, Parametros desconectados del propio proyecto y
  Delete(id) propio.
- `CambiarIdProyecto_DeEntidadExistente_Lanza` (d): comprueba además que otra modificación pendiente tampoco se guarda.
- `Insert_ConIdProyectoAjeno_Lanza` (minor 1).

### RED (pruebas nuevas, sin el arreglo)
`vstest ... /TestCaseFilter:"FullyQualifiedName~DalTests"`:
```
  Con error Update_ParametrosDeOtroProyecto_LanzaYNoModifica   Error de Assert.Fail. se esperaba InvalidOperationException
  Con error Update_ArticuloDeOtroProyecto_LanzaYNoModifica     (idem)
  Con error Delete_DeOtroProyecto_LanzaYLaFilaSigue            (idem)
  Correctas Update_YDelete_DelPropioProyecto_Funcionan
  Con error CambiarIdProyecto_DeEntidadExistente_Lanza         (idem)
  Con error Insert_ConIdProyectoAjeno_Lanza                    (idem)
Pruebas totales: 16   Correcto: 11   Incorrecto: 5
```

### GREEN
- `MSBuild DPI.sln -nologo -v:m`: `DPI -> D:\DESARROLLO\DPI\DPI\bin\DPI.dll`, `DPI.Tests -> ...\DPI.Tests.dll`, sin errores.
- `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll`: `Pruebas totales: 31  Correcto: 31`.
- sqlcmd: Proyecto=0, Articulo=0, CalcIncidenciaConjunta=0, RowData=0, Parametros=0.

### Archivos tocados en esta ronda
`DPI\DAL\Repositorios\RepositorioGenerico.cs`, `DPI\DAL\Repositorios\UnidadTrabajoDPI.cs`, `DPI.Tests\DalTests.cs`
(UTF-8 con BOM y CRLF).
