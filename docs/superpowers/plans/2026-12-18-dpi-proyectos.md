# DPI por proyectos - Plan de implementacion

> **Para ejecutores:** SUB-SKILL REQUERIDA: superpowers:subagent-driven-development (recomendada) o superpowers:executing-plans. Los pasos usan casillas `- [ ]`.
> **No hay git** en este proyecto: en lugar de "commit", cada tarea termina con su verificacion (build/test) y, las que tocan BD o muchos archivos, con un checkpoint de la Tarea 0.

**Objetivo:** que DPI trabaje por proyectos guardados en BD (lista, nuevo, abrir, datos generales, copiar, eliminar), con todos sus datos, procesos y ficheros aislados por proyecto.

**Arquitectura:** `Proyecto` en la BD `DPI` y `idProyecto` en las tablas de datos; el `idProyecto` activo sale siempre de la sesion validada (nunca del cliente) y entra en `UnidadTrabajoDPI(idProyecto)`, que filtra y sella cada entidad. Procedimientos almacenados con `@idProyecto`. Procesos largos en gestores por proyecto. Patron de `D:\DESARROLLO\DiAlma\DiAlma` (modelo) y `D:\DESARROLLO\Dimodu` (copia, JS).

**Tech:** ASP.NET MVC 5, .NET 4.8, EF6 database-first (`DPI.edmx`), SQL Server local (`sqlcmd -S localhost -E -C -d DPI`), MSBuild de VS 2026, MSTest 1.2.0 (ya en `..\packages`) con `vstest.console.exe`.

**Spec:** `D:\DESARROLLO\DPI\docs\superpowers\specs\2026-12-18-dpi-proyectos-design.md` (leerla entera; la seccion 6b son decisiones vinculantes).

## Restricciones globales

- `Proyecto`: `idProyecto int identity PK, nombre, cliente, elaborado, aprobado, fecha datetime, idUsuario nvarchar(128) NOT NULL`. **Sin columna `cerrado`** y sin Cerrar/Reabrir. Longitudes/nulabilidad: copiar de `D:\DESARROLLO\DiAlma\SQL\DiAlma_Create.sql` (~lineas 117-126).
- Scripts en `D:\DESARROLLO\DPI\SQL\`, nombre `AAAA-MM-DD_descripcion.sql`, idempotentes (`IF NOT EXISTS`/`IF OBJECT_ID`).
- Datos actuales de la BD `DPI` se descartan. PK de `Articulo`, `Pedido`, `RowData`, `CalcIncidenciaConjunta`, `IndicadoresRelMixtas`, `IndicadoresTop20` no cambian; `Parametros` e `ImportProgress` pasan a una fila por proyecto con PK `idProyecto` (se elimina la columna `Parametros.id`).
- FK `ON DELETE CASCADE` desde `Proyecto` solo a `Articulo`, `RowData`, `Parametros`, `ImportProgress`; `Pedido`, `CalcIncidenciaConjunta`, `IndicadoresRelMixtas`, `IndicadoresTop20` llevan `idProyecto` con FK sin cascada y `sp_EliminarProyecto` los borra en orden y en transaccion. Indice unico `Articulo(idProyecto, codigo)`; indices por `idProyecto` en `RowData` y `Pedido`.
- Parametros por defecto: porVentas 0.40, porPedidos 0.60, porPeso 0.00, porCoincidencia 99.70, nroSimulaciones 1000000, nroIndividuos 1000, porAlmacen 100.00, valorRelFuerte 63, corrVentas 30, corrRelaciones 100, incluirSolInicial 1.
- Niveles de menu: 0 sin proyecto; 1 proyecto abierto; 2 hay filas de `CalcIncidenciaConjunta` del proyecto; 3 algun `Articulo` con `ubicacion > 0`.
- Procesos: uno a la vez por proyecto, varios proyectos en paralelo; `DPI.MaxOptimizaciones` (appSetting, defecto 2), si esta lleno se rechaza con mensaje (sin cola). Eliminar/copiar/reimportar con proceso en curso se rechaza con mensaje.
- Ficheros: carpeta unica `Content/Files`, nombre `<idProyecto>_<guid>_<original>`, borrado en `finally`; nunca nombres fijos.
- Empresa: como Dimodu; sin `idEmpresa` solo ven los propios proyectos. Un proyecto ajeno es "inexistente".
- Archivos .cs existentes son UTF-8 con BOM y con tildes en comentarios; respetar el estilo del archivo que se edita.

## Foco de revision (entradas que el spec implica y ninguna tarea prueba de forma obvia)

1. GET/POST directo con el id de un proyecto de otra empresa (Cargar, DatosGenerales, Copiar, Eliminar) -> "no encontrado" y sin cambios. (Tarea 7)
2. Dos proyectos importan a la vez un CSV con el mismo nombre de archivo, y una importacion que falla a mitad -> ficheros distintos y ninguno queda en `Content/Files`. (Tarea 8)
3. Usuario sin `idEmpresa` (o inexistente en `AspNetUsers`) -> solo ve sus proyectos. (Tarea 5)
4. Maestro con codigos duplicados -> error claro y el maestro anterior del proyecto queda intacto (transaccion). (Tarea 8)
5. Proyecto activo eliminado desde otra pestana/sesion -> la siguiente accion redirige a `Proyecto/Index` (o JSON de error si es AJAX), sin 500. (Tarea 6)

---

### Tarea 0: Checkpoint y definiciones previas

**Archivos:** Crear `D:\DESARROLLO\DPI\SQL\DPI_definiciones_previas_2026-12-18.sql`; copia de seguridad fuera del proyecto.

- [ ] **Paso 1:** `BACKUP DATABASE DPI TO DISK='D:\Copia_Seguridad\DPI_previo_proyectos.bak' WITH INIT` via `sqlcmd -S localhost -E -C`. Verificar que el fichero existe y `RESTORE VERIFYONLY` responde OK.
- [ ] **Paso 2:** Copiar `D:\DESARROLLO\DPI\DPI` (sin `bin`, `obj`) a `D:\Copia_Seguridad\DPI_codigo_previo_proyectos\` (robocopy).
- [ ] **Paso 3:** Volcar con `sqlcmd` (`OBJECT_DEFINITION`, `-y 0`) los 7 SP y 3 vistas actuales a `DPI_definiciones_previas_2026-12-18.sql` (referencia, no se ejecuta). Verificar que contiene `sp_ImportarRowDataDesdeCSV` y `vPedidos`.

### Tarea 1: Proyecto de pruebas y pruebas SQL (rojo)

**Archivos:** Crear `DPI.Tests\DPI.Tests.csproj` (MSTest 1.2.0, net48, referencia a `DPI\DPI.csproj`), `DPI.Tests\app.config` (cadenas `DPIEntities`, `UsuariosEntities`, `DefaultConnection`, copiadas de `DPI\Web.config`), `SQL\tests\test_aislamiento.sql`; añadir el proyecto a `DPI.sln`.

**Interfaces:** Produce `test_aislamiento.sql` (se ejecuta con `sqlcmd -S localhost -E -C -d DPI -b -i SQL\tests\test_aislamiento.sql`; sale con error si una asercion falla; todo dentro de `BEGIN TRAN ... ROLLBACK`).

- [ ] **Paso 1:** Escribir `test_aislamiento.sql` con estas comprobaciones (cada una `IF <cond> THROW 50001,'<mensaje>',1`): crea proyectos P1 y P2 con idUsuario de prueba; inserta articulos `A1,A2` en P1 y `A1` en P2 (mismo codigo permitido entre proyectos; duplicado `A1` dentro de P1 debe fallar por el indice unico); RowData con pedidos en ambos; ejecuta `TransfRowDataToPedidos`, `sp_ActualizarVentasYPedidos`, `sp_RelacionarProductos`, `sp_IndicadoresTop20` para P1 y comprueba que **P2 no cambia** (conteos de `Pedido`, `CalcIncidenciaConjunta`, `IndicadoresTop20` de P2 = 0 y `Articulo.ventas` de P2 = 0); `sp_CopiarProyecto(P1,P3)` -> P3 tiene mismo numero de articulos/pedidos/parametros y ids de articulo distintos de P1; `sp_EliminarProyecto(P1)` deja 0 filas de P1 en las 8 tablas y no toca P2/P3.
- [ ] **Paso 2:** Ejecutarlo. Esperado: FALLA (no existen `Proyecto` ni las columnas).
- [ ] **Paso 3:** Crear `DPI.Tests.csproj` y un test trivial; `MSBuild DPI.Tests\DPI.Tests.csproj` compila y `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll` ejecuta 1 test.

### Tarea 2: Script de migracion de esquema

**Archivos:** Crear `SQL\2026-12-18_proyectos.sql`.

**Interfaces:** Produce tabla `Proyecto`, columnas `idProyecto int NOT NULL` en las 8 tablas, vistas `qArticulo`, `qRowData`, `vPedidos` con `idProyecto`.

- [ ] **Paso 1:** Escribir el script segun las restricciones globales: crear `Proyecto`; vaciar tablas (orden por FKs); `ALTER TABLE ... ADD idProyecto`; FKs (cascada solo donde dice la spec); `Parametros`: quitar `id` y PK -> `idProyecto`; `ImportProgress`: PK `idProyecto`; indices. Vistas: **quitar `TOP (n)`** de `qArticulo`/`qRowData` (con `TOP` global el filtro por proyecto devolveria filas de otro proyecto) y exponer `idProyecto`; `vPedidos` une `Articulo.idProyecto = RowData.idProyecto AND Articulo.codigo = RowData.codProd` y expone `idProyecto`. Todo con guardas `IF COL_LENGTH(...) IS NULL`, `CREATE OR ALTER VIEW`.
- [ ] **Paso 2:** Ejecutarlo dos veces seguidas con `sqlcmd -b`. Esperado: sin error ambas veces.
- [ ] **Paso 3:** Comprobar con `sqlcmd` que `Proyecto` no tiene `cerrado` y que cada una de las 8 tablas tiene `idProyecto`.

### Tarea 3: Procedimientos con `@idProyecto`, copiar y eliminar

**Archivos:** Crear `SQL\2026-12-18_proyectos_sp.sql`.

**Interfaces:** Produce (todos `CREATE OR ALTER`): `sp_ImportarRowDataDesdeCSV(@idProyecto int, @rutaArchivo nvarchar(255), @formatoArchivo nvarchar(MAX))`, `TransfRowDataToPedidos(@idProyecto int)`, `sp_ActualizarVentasYPedidos(@idProyecto int)`, `sp_RelacionarProductos(@idProyecto int)`, `sp_IndicadoresTop20(@idProyecto int)`, `sp_ActualizarUbicaciones(@idProyecto int, @UltimaUbicacion int)`, `sp_ActualizarDistanciaIndicadoresRelMixtas(@idProyecto int)`, `sp_CopiarProyecto(@idOrigen int, @idDestino int)`, `sp_EliminarProyecto(@idProyecto int)`.

- [ ] **Paso 1:** Reescribir cada SP desde `DPI_definiciones_previas_2026-12-18.sql` conservando su logica y acotando por `@idProyecto`: `TRUNCATE` -> `DELETE ... WHERE idProyecto`; `sp_ImportarRowDataDesdeCSV` mantiene `#TempData`, inserta con `idProyecto` y actualiza `ImportProgress WHERE idProyecto`; `sp_IndicadoresTop20` lee los `Parametros` del proyecto.
- [ ] **Paso 2:** `sp_CopiarProyecto`: copia `Articulo` (tabla de correspondencia `MERGE ... OUTPUT` idViejo->idNuevo), `RowData`, `Pedido`, `CalcIncidenciaConjunta`, `IndicadoresRelMixtas`, `IndicadoresTop20` (ids remapeados) y `Parametros`, todo en una transaccion. `sp_EliminarProyecto`: borra `CalcIncidenciaConjunta`, `IndicadoresRelMixtas`, `IndicadoresTop20`, `Pedido` y luego `Proyecto` (la cascada limpia el resto), en transaccion.
- [ ] **Paso 3:** Ejecutar el script dos veces (`-b`) y luego `test_aislamiento.sql`. Esperado: sin errores (el test de la Tarea 1 pasa a verde).

### Tarea 4: Modelo EF

**Archivos:** Modificar `DPI\DPI.edmx`, `DPI\Model1.Context.cs`, `Articulo.cs`, `Pedido.cs`, `RowData.cs`, `Parametros.cs`, `CalcIncidenciaConjunta.cs`, `IndicadoresRelMixtas.cs`, `IndicadoresTop20.cs`, `qArticulo.cs`, `qRowData.cs`; crear `DPI\Proyecto.cs`, `DPI\Models\IDeProyecto.cs`, `DPI\Models\ProyectoPartials.cs`; modificar `Usuarios.edmx`, `AspNetUsers.cs`; probar en `DPI.Tests\ModeloEfTests.cs`.

**Interfaces:** Produce `interface IDeProyecto { int idProyecto { get; set; } }` implementada (via `partial class`) por `Articulo, Pedido, RowData, Parametros, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20, qArticulo, qRowData`; `DPIEntities.Proyecto` (`DbSet<Proyecto>`); `Proyecto` con las 7 columnas; `AspNetUsers.idEmpresa` (`int`, nullable si la columna lo es), `Nombre`, `Apellidos`.

- [ ] **Paso 1 (test rojo):** `ModeloEfTests.ContextoExponeProyecto`: con `new DPIEntities()`, `ctx.Proyecto.Count() >= 0`, `ctx.Articulo.Select(a => a.idProyecto).Take(1).ToList()` no lanza; `ModeloEfTests.UsuariosExponeIdEmpresa`: `new UsuariosEntities().AspNetUsers.Select(u => u.idEmpresa).Take(1).ToList()` no lanza. Marcar `[TestCategory("BD")]`. Ejecutar: FALLA.
- [ ] **Paso 2:** Editar los tres bloques del `.edmx` (SSDL, CSDL, MSL) y el diagrama: entidad y conjunto `Proyecto`, propiedad `idProyecto` en las 9 entidades/vistas, asociaciones `Proyecto 1..*` hacia las 4 tablas con cascada, `Parametros` con clave `idProyecto` (sin `id`), `ImportProgress` solo si ya estaba en el modelo. Actualizar a mano las clases generadas para que coincidan.
- [ ] **Paso 3:** Hacer lo mismo con `Usuarios.edmx`/`AspNetUsers.cs` (`idEmpresa`, `Nombre`, `Apellidos`).
- [ ] **Paso 4:** `MSBuild DPI\DPI.csproj` sin errores; `vstest.console.exe` -> los dos tests pasan. Si queda tiempo del usuario: en VS, "Actualizar modelo desde la base de datos" no debe proponer cambios (anotarlo como verificacion manual pendiente).

### Tarea 5: Servicios base (empresa, parametros, menu)

**Archivos:** Crear `DPI\Servicios\UsuariosDeLaEmpresa.cs`, `DPI\Servicios\ParametrosPorDefecto.cs`, `DPI\Servicios\MenuProyecto.cs`; pruebas en `DPI.Tests\ServiciosTests.cs`. Referencia: `D:\DESARROLLO\Dimodu\Dimodu.Nucleo\Servicios\UsuariosDeLaEmpresa.cs`.

**Interfaces:**
- `namespace DPI.Servicios`; `static class UsuariosDeLaEmpresa { static List<string> ConElPropioUsuario(IEnumerable<string> idsDeLaEmpresa, string idUsuario); static bool Pertenece(string idPropietario, string idUsuario); static List<string> Ids(string idUsuario); static List<string> IdsDeLaEmpresa(IQueryable<AspNetUsers> usuarios, string idUsuario); }` (misma semantica que Dimodu).
- `static class ParametrosPorDefecto { static Parametros Crear(int idProyecto); }`
- `static class MenuProyecto { static int Nivel(bool abierto, bool tieneCalculados, bool tieneUbicaciones); static int Calcular(UnidadTrabajoDPI db); }` (`Calcular` consulta `CalcIncidenciaConjunta.Any()` y `Articulo.Any(a => a.ubicacion > 0)` del proyecto de `db`).

- [ ] **Paso 1 (tests rojos), con aserciones literales:** `ConElPropioUsuario(null, "u1")` == `["u1"]`; `ConElPropioUsuario(["a","a","", "b"], "u1")` == `["a","b","u1"]`; **usuario sin empresa**: `IdsDeLaEmpresa` sobre una lista en memoria donde `u1` no existe devuelve lista vacia y `ConElPropioUsuario` la deja en `["u1"]`; `Pertenece("u1","u1")` es true sin consultar BD; `Pertenece(null,"u1")` es false; `ParametrosPorDefecto.Crear(7)` tiene `idProyecto==7`, `porVentas==0.40m`, `porPedidos==0.60m`, `porCoincidencia==99.70m`, `nroSimulaciones==1000000`, `nroIndividuos==1000`, `valorRelFuerte==63`, `corrVentas==30`, `corrRelaciones==100`, `incluirSolInicial==true`; `MenuProyecto.Nivel(false,true,true)==0`, `(true,false,false)==1`, `(true,true,false)==2`, `(true,true,true)==3`, `(true,false,true)==1`.
- [ ] **Paso 2:** Ejecutar: FALLAN (no compila). Implementar las tres clases (UsuariosDeLaEmpresa copiada de Dimodu con namespace `DPI.Servicios`). Ejecutar: PASAN. `MSBuild` limpio.

### Tarea 6: Sesion de proyecto, filtro y DAL por proyecto

**Archivos:** Crear `DPI\Servicios\ProyectoSesion.cs`, `DPI\Filters\ProyectoActivoAttribute.cs`; modificar `DPI\DAL\Repositorios\RepositorioGenerico.cs`, `UnidadTrabajoDPI.cs`; pruebas `DPI.Tests\DalTests.cs`.

**Interfaces:**
- `static class ProyectoSesion { static int? IdProyecto(HttpSessionStateBase s); static string IdUsuario(HttpSessionStateBase s); static void Abrir(HttpSessionStateBase s, Proyecto p, int opMenu); static void Cerrar(HttpSessionStateBase s); }` (claves `idProyecto`, `proyecto`, `opMenu`, `idUsuario`; `Cerrar` las pone a null/0).
- `RepositorioGenerico<TEntity>(DPIEntities contexto = null, Expression<Func<TEntity,bool>> filtroBase = null)`: `Get`, `GetByID`/`Existe` y `Insert` aplican `filtroBase`.
- `UnidadTrabajoDPI(int idProyecto)` y propiedad `int IdProyecto`; todos los `*Repository` usan filtro `idProyecto == IdProyecto`; `Save()` asigna `idProyecto` a las entidades `IDeProyecto` en estado `Added`. Se elimina el constructor sin parametros (los controladores lo pasaran en la Tarea 9) y los accesos SQL directos reciben `IdProyecto`.
- `[ProyectoActivo]` (`ActionFilterAttribute`, `OnActionExecuting`): lee el id de sesion, comprueba en BD que el proyecto existe y `UsuariosDeLaEmpresa.Pertenece(p.idUsuario, idUsuario)`; si no, `ProyectoSesion.Cerrar` y redirige a `Proyecto/Index` (si `Request.IsAjaxRequest()` devuelve `JsonResult` con `ProjectActionResult{Success=false, ActionMessage="Seleccione un proyecto"}`). Pone `filterContext.Controller.ViewBag.idProyecto`.

- [ ] **Paso 1 (tests rojos, integracion BD):** con dos proyectos de prueba creados en el test (y borrados al final), `new UnidadTrabajoDPI(p1).ArticuloRepository.Get()` solo devuelve articulos de `p1`; `Insert` de un `Articulo` sin tocar `idProyecto` y `Save()` lo deja con `idProyecto == p1`; `Existe(idArticuloDeP2)` desde la unidad de `p1` es false. **Foco 5:** una prueba del filtro (fake `ActionExecutingContext` con sesion con `idProyecto` de un proyecto borrado) deja `filterContext.Result` como `RedirectToRouteResult` a `Proyecto/Index`.
- [ ] **Paso 2:** Ejecutar: FALLAN. Implementar. Ejecutar: PASAN. (`MSBuild` del proyecto web fallara hasta la Tarea 9 por los controladores; compilar solo `DPI.Tests` no es posible: por eso esta tarea y la 9 se verifican juntas con `MSBuild DPI\DPI.csproj` al final de la Tarea 9. En esta tarea basta que los tests pasen cuando la solucion compile: dejar los controladores existentes compilando con un parche minimo `new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session) ?? 0)`.)

### Tarea 7: Modulo Proyecto (controlador, vistas, JS, menu)

**Archivos:** Crear `DPI\Controllers\ProyectoController.cs`, `DPI\Views\Proyecto\Index.cshtml`, `DPI\Views\Proyecto\DatosGenerales.cshtml`, `DPI\Scripts\DPI\DPI-project.js`; modificar `DPI\Views\Shared\_Menu.cshtml`, `_Layout.cshtml`, `DPI\DPI.csproj` (nuevos archivos), `DPI\Controllers\DPIController.cs` (usa `MenuProyecto.Calcular`); pruebas `DPI.Tests\ProyectoControllerTests.cs`. Referencias: `D:\DESARROLLO\DiAlma\DiAlma\Controllers\ProyectoController.cs` y `Views\Proyecto\*`, `D:\DESARROLLO\Dimodu\Dimodu\Scripts\Dimodu\Dimodu-project.js`.

**Interfaces:** `[Authorize] ProyectoController` con `ActionResult Index()`, `ActionResult Nuevo()`, `ActionResult Nuevo([Bind(Include="nombre,cliente,elaborado,aprobado")] Proyecto p)` (idUsuario de sesion, `fecha = DateTime.Now`, crea fila de `Parametros` con `ParametrosPorDefecto.Crear`, abre el proyecto), `JsonResult Cargar(int id)`, `ActionResult DatosGenerales(int? id)` GET/POST (el POST ignora el `idUsuario` recibido), `JsonResult Copiar(int id)` (nuevo proyecto = nombre + "_copia" recortado a 50, llama a `sp_CopiarProyecto`), `JsonResult Eliminar(int id)` (llama a `sp_EliminarProyecto`, `ProyectoSesion.Cerrar` si era el activo). Todas devuelven `ProjectActionResult` en JSON salvo las vistas. Privado `Proyecto Accesible(int id)`: null si no existe o no `Pertenece`. `Copiar`/`Eliminar` rechazan con mensaje "el proyecto tiene un proceso en curso" si `ProyectoOcupado.Hay(id)` (clase de la Tarea 8; hasta entonces stub que devuelve false).

- [ ] **Paso 1 (tests rojos):** **Foco 1**: con un proyecto de otra empresa (usuario sintetico sin relacion), `Cargar`, `DatosGenerales` GET/POST, `Copiar` y `Eliminar` devuelven "no encontrado" (`Success=false` o `HttpNotFoundResult`) y el proyecto sigue existiendo sin cambios; `Index` solo lista proyectos de la empresa; `Nuevo` POST con `idUsuario` inyectado en el formulario guarda el de la sesion; `Copiar` produce nombre `<=50` y `Parametros` propios.
- [ ] **Paso 2:** Ejecutar: FALLAN. Implementar controlador y vistas copiando el estilo de DiAlma (tabla de proyectos, botones Nuevo/Abrir/Copiar/Eliminar con `confirmarAbandonar` de Dimodu-project.js), `DPI-project.js` con `createProject/openProject/removeProject/copyProject/loadProjects`. `_Menu.cshtml`: nuevo primer item "Proyectos" siempre habilitado y nombre del proyecto activo (`Session["proyecto"]`); resto de items segun `Session["opMenu"]` (0..3) con el patron `disabled`/sin `href` ya usado. Ejecutar: PASAN.
- [ ] **Paso 3:** `MSBuild DPI\DPI.csproj` sin errores. Prueba manual descrita en Tarea 11.

### Tarea 8: Procesos por proyecto y ficheros

**Archivos:** Crear `DPI\Models\Clases\GestorProcesos.cs`, `DPI\Models\Clases\ArchivosImportacion.cs`, `DPI\Models\Clases\ProyectoOcupado.cs`; modificar `BackgroundProcessBase.cs`, `BackgroundService.cs` (`GeneticAlgorithmService`), `clsIS_Articulo.cs`, `clsIS_Rowdata.cs`, `ImportService.cs`, `clsIndicadores.cs`; pruebas `DPI.Tests\ProcesosTests.cs`.

**Interfaces:**
- `class GestorProcesos<T> where T : class { T Para(int idProyecto, Func<int,T> fabrica); bool Existe(int idProyecto); void Quitar(int idProyecto); }` (`ConcurrentDictionary<int,T>`).
- `GeneticAlgorithmService.Para(int idProyecto)`, `IS_Articulo.Para(int idProyecto)`, `IS_RowData.Para(int idProyecto)` sustituyen a `.Instance`; cada servicio conoce su `IdProyecto` y lo pasa a SQL/SP. `static class LimiteOptimizaciones { static bool TryReservar(int idProyecto); static void Liberar(int idProyecto); }` (maximo leido de appSetting `DPI.MaxOptimizaciones`, defecto 2; re-reservar un proyecto ya reservado devuelve false).
- `static class ProyectoOcupado { static bool Hay(int idProyecto); }` (true si algun servicio del proyecto esta en curso).
- `static class ArchivosImportacion { static string RutaTemporal(string carpeta, int idProyecto, string nombreOriginal); static void Eliminar(string ruta); }`; `RutaTemporal` = `<carpeta>\<idProyecto>_<guid>_<nombre saneado>` (sin separadores de ruta ni `..`).

- [ ] **Paso 1 (tests rojos):** `GestorProcesos.Para(1, f)` dos veces devuelve la misma instancia y `Para(2, f)` otra distinta; `LimiteOptimizaciones` con maximo 2: `TryReservar(1)`, `TryReservar(2)` true, `TryReservar(3)` false, tras `Liberar(1)` `TryReservar(3)` true, `TryReservar(2)` de nuevo false. **Foco 2**: `RutaTemporal(c,1,"x.csv") != RutaTemporal(c,2,"x.csv")`, y con `nombreOriginal="..\\..\\evil.csv"` el resultado sigue dentro de `carpeta`; simular importacion que lanza excepcion tras crear el fichero y comprobar que el `finally` lo elimina (helper `ArchivosImportacion.Usar(ruta, Action)` o patron equivalente). **Foco 4**: importar maestro con codigo duplicado dentro del mismo proyecto (BD de prueba): lanza error de mensaje legible y los articulos previos del proyecto siguen en su sitio (la importacion borra y reinserta en **una sola transaccion**).
- [ ] **Paso 2:** Ejecutar: FALLAN. Implementar: los `.Instance` pasan a `Para(idProyecto)`; `IS_Articulo`: `DELETE FROM Articulo WHERE idProyecto=@p` y el `SqlBulkCopy` con `idProyecto` mapeado, ambos en la misma transaccion y tras borrar los calculados del proyecto; `IS_RowData`: llama a `sp_ImportarRowDataDesdeCSV` con `@idProyecto`; `clsIndicadores`: `DELETE ... WHERE idProyecto`; el progreso lee `ImportProgress WHERE idProyecto`. Ejecutar: PASAN.

### Tarea 9: Adaptar controladores existentes

**Archivos:** Modificar `DPI\Controllers\ArticuloController.cs`, `RowDataController.cs`, `WarehouseController.cs`, `ParametrosController.cs`, `PlantillaController.cs`, `DPIController.cs`; `DPI\Models\Validators\*` si usan `Parametros.id`.

- [ ] **Paso 1:** `[ProyectoActivo]` a nivel de clase en `Articulo`, `RowData`, `Warehouse`, `Parametros` (heredan o añaden `[Authorize]`); `PlantillaController.Db` pasa a `new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session).Value)` creado por peticion (no propiedad compartida); `DPIController.Index` deja de exigir proyecto (mensaje de bienvenida) pero usa `opMenu`.
- [ ] **Paso 2:** Sustituir toda llamada SQL directa/`ExecuteStoreCommand`/`SqlQuery` (20 en el codigo: `grep -rn "ExecuteStoreCommand\|SqlQuery\|SqlConnection(" DPI\Controllers DPI\Models DPI\DAL`) para pasar `@idProyecto`; las vistas `qArticulo`/`qRowData` ya no traen `TOP`: añadir `.OrderBy(...).Take(12)` y `.Take(5)` en `ArticuloController.cs:33,172` y `RowDataController.cs:38,49`. `Parametros`: Index lee la fila del proyecto, Guardar actualiza esa fila. `UbicacionesXLS`: generar en memoria o con `ArchivosImportacion.RutaTemporal` y borrar tras servir (nunca `Ubicaciones.xlsx` fijo). `IniciarImportacion`: guardar el CSV con `ArchivosImportacion.RutaTemporal(Server.MapPath("~/Content/Files/"), idProyecto, nombre)` y borrarlo en `finally`/al terminar el proceso.
- [ ] **Paso 3:** `MSBuild DPI\DPI.csproj` sin errores ni avisos nuevos. `grep -rn "TRUNCATE\|DELETE FROM\|\.Instance" DPI\Controllers DPI\Models DPI\DAL` solo debe mostrar codigo comentado o acotado por `idProyecto`; sin `.Instance` de los tres servicios.

### Tarea 10: Limpieza de restos

**Archivos:** Eliminar `DPI\Views\Proyecto\Datos_Generales.cshtml`, `Delete.cshtml`, `InformeXpl_pdf.cshtml` (antiguos; quitar sus entradas de `DPI.csproj` lineas ~653-655), `DPI\Views\Shared\_Layout_Default.cshtml`, `DPI\Content\Dimedonde.css`, `DimPasi.css`, `DPI\DimPasi.csproj.user`, `Dimedonde.csproj.user`; **mantener** `DPI\Controllers\ProjectActionResult.cs` (la Tarea 7 lo usa); renombrar namespaces `Dimedonde` en `clsFileHandler.cs` y `WarehouseGeneticAlgorithm.cs`; quitar la referencia a `Scripts/Dimedonde/jquery.custom-file-input.js` de `Views\RowData\Index.cshtml`; borrar `Session["idProyecto"]=null` huerfanos solo si sustituidos por `ProyectoSesion.Cerrar`.

- [ ] **Paso 1:** Eliminar, `MSBuild` sin errores; con `-p:MvcBuildViews=true` ya no debe fallar ninguna vista por `DimPasi`/`Proyecto`.

### Tarea 11: Verificacion final

- [ ] **Paso 1:** `sqlcmd -b -i SQL\tests\test_aislamiento.sql` OK; `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll` todo verde; `MSBuild DPI\DPI.csproj -p:MvcBuildViews=true` sin errores.
- [ ] **Paso 2 (manual con el usuario, en `http://localhost:53469/DPI`):** (a) entrar, crear dos proyectos; (b) en cada uno importar maestro + RowData, Actualizar, Parametros, Ubicar, ver Resultados, y comprobar que no se mezclan; (c) copiar un proyecto y comparar; (d) eliminar uno y ver que `Content/Files` no conserva archivos; (e) con un usuario de otra empresa comprobar que no ve los proyectos; (f) "Actualizar modelo desde la base de datos" en VS no propone cambios.
- [ ] **Paso 3:** Criterios de aceptacion 1-7 del spec marcados uno a uno en el informe final.

---

## Autorrevision

- **Cobertura del spec:** 5.1 -> Tareas 2-3; 5.2 -> Tarea 4; 5.3 (UsuariosDeLaEmpresa, filtro, DAL, Proyecto, procesos, ficheros, menu, Parametros) -> Tareas 5-9; limpieza -> 10; criterios 1-7 -> Tareas 1, 3, 7, 8, 11. Cerrar/reabrir y `cerrado` quedan fuera de forma explicita.
- **Consistencia de nombres:** `ProyectoSesion`, `UnidadTrabajoDPI(int)`, `IDeProyecto`, `GestorProcesos<T>`, `ArchivosImportacion.RutaTemporal`, `ProyectoOcupado.Hay`, `MenuProyecto.Nivel/Calcular`, `ParametrosPorDefecto.Crear` coinciden entre tareas; los SP usan `@idProyecto`/`@idOrigen`/`@idDestino` igual en Tareas 1, 3 y 7.
- **Riesgo conocido:** la Tarea 6 deja el proyecto web sin compilar entre su inicio y la Tarea 9 salvo el parche minimo indicado; ejecutar 6 y 9 seguidas.
