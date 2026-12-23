# Tarea 9 - Informe del implementador

Status: DONE_WITH_CONCERNS (preocupaciones menores al final)

## Que se hizo (por punto del encargo)

A. `[ProyectoActivo]` a nivel de clase en `ArticuloController`, `RowDataController` (heredan `[Authorize]` de `PlantillaController`),
   `WarehouseController` y `ParametrosController` (`[Authorize]` explicito). `Db` = `new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session).Value)`
   perezosa por peticion en `PlantillaController`, `WarehouseController`, `ParametrosController` (retirados los `?? 0` y los comentarios
   provisionales / `TODO: Verificar` con `.Instance` comentado de Warehouse). `DPIController` sin cambios (solo `[Authorize]`).
B. El filtro, con proyecto valido, calcula `MenuProyecto.Calcular(new UnidadTrabajoDPI(id))` (using) y lo deja en
   `HttpContext.Items["opMenu"]` siempre y en `Session["opMenu"]` solo si `ProyectoSesion.Escribible(sesion)` (no ReadOnly). Al rechazar,
   `ProyectoSesion.Cerrar` tambien solo si la sesion es escribible. `_Menu.cshtml` lee `Context.Items["opMenu"] ?? Session["opMenu"]`.
C. `ProyectoSesion.IdUsuario(HttpSessionStateBase, IPrincipal)`: sesion primero; si falta y el principal esta autenticado, `Identity.GetUserId()`
   y lo re-guarda en sesion si es escribible. Usado por `[ProyectoActivo]` (`http.User`) y por `ProyectoController.IdUsuario()` (antes tenia su propia copia).
   `ProyectoSesion.Escribible(s)` = `s != null && !s.IsReadOnly`.
D. `ParametrosController.Guardar`: con `using (var ind = new Indicadores(Db.IdProyecto))` lee la fila del proyecto de sesion
   (`ind.Db.ParametrosRepository.Consulta().FirstOrDefault()`), si no existe la crea con `ParametrosPorDefecto.Crear(id)` + Insert, copia
   explicitamente los 11 campos editables del modelo posteado (`CopiarEditables`) y llama `ind.ActIndicadorRelMixta(fila)`; el `idProyecto`
   posteado se ignora. `Indicadores.ActIndicadorRelMixta(param)` ya no hace `Update` sobre entidades seguidas por su unidad (solo si estan
   Detached), con lo que funciona con la fila leida o insertada; la version sin parametro delega en ella. `Index` usa la fila del proyecto
   (o la de defecto si faltara). Vista `Parametros/Index.cshtml`: quitado el `HiddenFor(idProyecto)` y el `idProyecto` del JS; comentario
   corregido ("Guardar actualiza siempre la fila del proyecto de la sesion").
   Bug previo corregido (necesario para guardar parametros en nivel 1): `RelacionAnalyzer.ValorRelacionFuerte` hacia `ElementAt(0)` sobre lista
   vacia cuando el proyecto no tiene `CalcIncidenciaConjunta` -> ahora umbral 0 (`relaciones.Count > 0 && ...`).
E. `ArticuloController.PrimerosArticulos()` = `qArticuloRepository.Consulta().OrderBy(a => a.id).Take(12)` (Index y GetImportStatus);
   `RowDataController.PrimerasLineas()` = `qRowDataRepository.Consulta().OrderBy(r => r.linea).Take(5)` (Datos y GetUpdatedTableData).
   Se usa `Consulta()` (IQueryable) para que el TOP vaya al servidor (`Get()` materializa).
F. `PlantillaController.ObtenerArchivo` -> `RutaPlantilla(carpeta, nombre)` (static, probada): rechaza nulo/blanco, caracteres de
   `GetInvalidFileNameChars`, nombres con ruta/unidad (`Path.GetFileName(n) != n`), `.`/`..`, y comprueba que `GetFullPath` queda bajo la carpeta
   y que el fichero existe; si no, `HttpNotFound()` (antes `return null`).
G. `Indicadores : IDisposable` (libera su unidad) y `RelacionAnalyzer : IDisposable` (tambien creaba una unidad sin liberar); usados con `using`
   en Warehouse.ActualizarIndicadores, Parametros.Guardar e Indicadores. En `RowDataController.Relaciones` se elimino el `RelacionAnalyzer`
   cuyo resultado no se usaba. `Dispose(bool)` que libera `_db` en `PlantillaController` (cubre Articulo/RowData), `WarehouseController` y
   `ParametrosController`. Procesos en segundo plano: ya usan su propia unidad (T8); `OptimizeWarehouse` lee ahora los Parametros con
   `Consulta().AsNoTracking()` porque el objeto se usa en el hilo despues de liberar la unidad de la peticion.
H. `ProyectoController.Eliminar`, tras `sp_EliminarProyecto`: `GeneticAlgorithmService.Quitar`, `IS_Articulo.Quitar`, `IS_RowData.Quitar`
   (nuevos `public static`, delegan en `GestorProcesos.Quitar`) y `LimiteOptimizaciones.Liberar(id)`.
I. Busqueda final: ver abajo.

No hecho (segun encargo): GRANT BULK, borrado de vistas antiguas, antiforgery en JSON de Proyecto. `[ValidateAntiForgeryToken]`: mismos
recuentos que el snapshot 8 en todos los controladores (Account 6, Manage 8, Proyecto 2; Parametros.Guardar sigue con el atributo comentado como estaba).

## Pruebas (TDD)

Nuevo `DPI.Tests\ControladoresTests.cs` (16 pruebas, registrado en DPI.Tests.csproj). Se ajustaron los dobles de `DalTests.cs`
(`IsReadOnly`, `Items`, `User`) porque el filtro ahora los usa.

RED (con stubs temporales `ProyectoSesion.IdUsuario(s,u)=>IdUsuario(s)` y `RutaPlantilla=>Path.Combine` para que compilara; antes, error CS1501/CS0117):
```
Con error Controladores_DeDatos_TienenProyectoActivoYAuthorize   -> ArticuloController sin [ProyectoActivo]
Con error Filtro_PoneOpMenuEnItemsYEnSesion_SegunLosCalculadosDelProyecto -> Se esperaba <1>, pero es <(null)>
Con error Filtro_SesionDeSoloLectura_PoneItemsYNoEscribeLaSesion -> Se esperaba <2>, pero es <(null)>
Con error ProyectoSesion_IdUsuario_SinSesion_UsaElPrincipalYLoGuarda -> Se esperaba <u-principal>, pero es <(null)>
Con error ProyectoSesion_IdUsuario_SesionDeSoloLectura_NoLaEscribe -> idem
Con error Filtro_SesionSinIdUsuario_ConPrincipalAutenticado_DejaPasar -> con la autenticacion vigente no debe rechazar
Con error Parametros_Guardar_ConIdProyectoAjeno_ActualizaElActivoYNoElOtro -> "La entidad Parametros no existe en el proyecto activo (entidad de otro proyecto)."
Con error Parametros_Guardar_SinFilaNiDatos_CreaLaFilaDelActivo -> "El indice estaba fuera del intervalo..."
Con error Articulo_Index_Muestra12OrdenadosPorId -> Numero diferente de elementos
Con error RutaPlantilla_SoloFicherosDeLaCarpeta / ObtenerArchivo_FueraDeLaCarpeta_404_YDentro_Fichero
Con error Indicadores_EsDesechable
Con error ProyectoController_Eliminar_QuitaLosProcesosYLaPlaza -> AreNotSame
```
(3 pasaban ya: `IdUsuario_LaSesionTienePrioridad`, `IdUsuario_SinAutenticar_Null`, `ProyectoController_SesionSinIdUsuario..._Carga`,
este ultimo porque ProyectoController ya tenia su fallback propio; queda como prueba de regresion del refactor.)

GREEN:
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m  -> DPI.dll, DPI.Tests.dll; solo los 3 CS0168 preexistentes (RowDataController 268/272, clsRowDataHandler 59)
vstest DPI.Tests.dll -> Pruebas totales: 83  Correcto: 83
```
BD real tras las pruebas: `Proyecto` 0 filas (0 de prueba), Articulo/Parametros/CalcIncidenciaConjunta/IndicadoresRelMixtas 0.

## I. Busqueda final

`grep -rn "TRUNCATE\|DELETE FROM\|\.Instance\|new UnidadTrabajoDPI()" DPI\Controllers DPI\Models DPI\DAL DPI\Filters DPI\Servicios` (sin bin/obj/_bak_accesos):
```
Controllers/ArticuloController.cs:151   //  DELETE FROM Articulo;                      (comentado)
Controllers/RowDataController.cs:140    //  IS_RowData.Instance.StartImportExcel       (comentado)
Models/Clases/clsIndicadores.cs:37      comentario "(antes TRUNCATE TABLE ...)"
Models/Clases/clsIndicadores.cs:43      DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @idProyecto
Models/Clases/clsIS_Articulo.cs:87      DELETE FROM dbo.Articulo WHERE idProyecto = @idProyecto
Models/Clases/GestorProcesos.cs:9       comentario "(sustituye a los singleton .Instance)"
Models/Clases/ImportService.cs:31-34    DELETE FROM CalcIncidenciaConjunta/IndicadoresRelMixtas/IndicadoresTop20/Pedido WHERE idProyecto = @idProyecto
Models/Clases/ImportService.cs:115      // TRUNCATE TABLE RowData                       (comentado)
```
Ningun `new UnidadTrabajoDPI()` sin proyecto; ningun `?? 0`, `TODO T8/T9` ni `.Instance` activo.

SQL directo restante (todos con `@idProyecto` = `Db.IdProyecto`/`IdProyecto` de la unidad o servicio del proyecto):
ArticuloController:33 (count Articulo WHERE idProyecto), :223 (`TransfRowDataToPedidos @p0`); RowDataController:34 (count RowData WHERE idProyecto);
WarehouseController:63/86/109 (SP con @idProyecto); clsIndicadores:24 (sp_IndicadoresTop20 @idProyecto), :40 (DELETE acotado);
clsIS_Rowdata:60/97/113 (ImportProgress / sp_ImportarRowDataDesdeCSV / progreso, todos WHERE/param idProyecto); clsIS_Articulo:80;
BackgroundService:115/295 (`sp_ActualizarUbicaciones @p0` con IdProyecto). ProyectoController:54/244 (`sp_CopiarProyecto`/`sp_EliminarProyecto`
con ids validados por `Accesible`). `UnidadTrabajoDPI.ExecuteStoreCommand/SqlQuery/CollectionFromSql` publicos: sin llamadas sin parametro
de proyecto (conocido, diferido de T6). `RowDataController:257 Db.Context.Database.Connection.Close()` y `clsIndicadores:84 Db.Context.Entry(...)`:
infraestructura, no consultan datos.

Consultas EF en controladores/filtro (todas seguras):
- Via repositorios de `Db` (filtro `idProyecto == Db.IdProyecto`, unidad creada con el id de la sesion validada por `[ProyectoActivo]`):
  ArticuloController:23, :59; ParametrosController:26, :50, :54 (Insert sellado por Save); RowDataController:24, :225, :228, :229, :250, :252,
  :255, :282, :283, :284; WarehouseController:159, :172, :210, :211, :236, :237, :303.
- `DPIEntities` directo sobre `Proyecto` (tabla raiz, no lleva idProyecto): ProyectoController:67 (`Where ids.Contains(idUsuario)` de la
  empresa), :107/:209 (alta con idUsuario de sesion), :162 (`Find` del id validado por `Accesible`), :274 (`Accesible`, luego `Pertenece`);
  ProyectoActivoAttribute:33 (lectura del proyecto de sesion, luego `Pertenece`).
- `ctx.Parametros` en ProyectoController:109/:171/:212: alta/consulta de la fila del proyecto recien creado o validado (`x.idProyecto == fila.idProyecto`).

## Archivos tocados
- DPI\Filters\ProyectoActivoAttribute.cs
- DPI\Servicios\ProyectoSesion.cs
- DPI\Controllers\ArticuloController.cs, RowDataController.cs, WarehouseController.cs, ParametrosController.cs, PlantillaController.cs, ProyectoController.cs
- DPI\Models\Clases\clsIndicadores.cs, clsRelacionAnalyzer.cs, BackgroundService.cs, clsIS_Articulo.cs, clsIS_Rowdata.cs (`Quitar`)
- DPI\Views\Shared\_Menu.cshtml, DPI\Views\Parametros\Index.cshtml
- DPI.Tests\ControladoresTests.cs (nuevo, registrado en DPI.Tests.csproj), DPI.Tests\DalTests.cs (dobles)
- DPI.csproj sin cambios (no hay archivos nuevos en el web). `DPIController.cs` y `Models\Validators\*` sin cambios (no usan `Parametros.id`).
Codificacion: UTF-8 con BOM conservado; CRLF restaurado (unix2dos) en Articulo/RowData/clsIndicadores tras una edicion con sed que lo habia quitado.

## Autorrevision
- Completitud: A-I hechos; brief Paso 2 ya estaba adelantado por T8 (UbicacionesXLS en memoria, IniciarImportacion con ruta unica y borrado).
- Calidad: el filtro hace 1 consulta de Proyecto + 2 EXISTS por peticion (tambien en los sondeos AJAX de Warehouse/RowData), y
  `Pertenece` consulta la BD Usuarios cuando el propietario es otro usuario de la empresa (diseno de T6, no cambiado).
- YAGNI: no se tocaron consultas que cargan tablas completas con `Get()` (comportamiento previo).

## Preocupaciones / dudas
1. `Eliminar`: la comprobacion `Ocupado` y el `Quitar` no son atomicos frente a un proceso lanzado en ese instante desde otra pestana (mismo
   caso diferido de T8: atomicidad Hay+Start). Si ocurriera, el proceso quedaria huerfano fuera del gestor y fallaria al escribir (proyecto borrado).
2. `RelacionAnalyzer.ValorRelacionFuerte`: corregido solo el caso de lista vacia; la logica `Count >= posLista` + `ElementAt(posLista/2)` se mantiene.
3. `Indicadores.ActIndicadorRelMixta` borra las relaciones mixtas (conexion aparte, ya confirmado) antes de `Save()`; si el Save fallara quedarian
   borradas sin reinsertar (previo).
4. `ObtenerArchivo` no lo usa ninguna vista y no existe `Content/Files/Plantillas`; queda seguro (404). Candidato a borrar en T10 si no se usa.
5. `Parametros.Guardar` sigue sin `[ValidateAntiForgeryToken]` (comentado desde el origen); no se toca (decision antiforgery diferida al usuario).
