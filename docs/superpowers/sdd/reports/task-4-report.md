# Informe Tarea 4: Modelo EF (DPI.edmx, clases generadas, Usuarios.edmx)

Status: DONE_WITH_CONCERNS (preocupaciones menores, ver al final)

## Esquema real comprobado (sqlcmd)
- `Proyecto`: idProyecto int identity PK, nombre varchar(50) NOT NULL, cliente varchar(50) NOT NULL, elaborado varchar(50) NULL, aprobado varchar(50) NULL, fecha datetime NOT NULL, idUsuario **nvarchar(256)** NOT NULL. Sin `cerrado`.
- `idProyecto int NOT NULL` en Articulo, Pedido, RowData, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20, Parametros (PK), ImportProgress. Columna añadida al final en las tablas; primera columna en las vistas qArticulo/qRowData.
- FK: CASCADE en FK_Articulo_Proyecto, FK_RowData_Proyecto, FK_Parametros_Proyecto, FK_ImportProgress_Proyecto; NO_ACTION en FK_Pedido_Proyecto, FK_CalcIncidenciaConjunta_Proyecto, FK_IndicadoresRelMixtas_Proyecto, FK_IndicadoresTop20_Proyecto.
- `Usuarios.AspNetUsers`: Nombre nvarchar(256) NOT NULL, Apellidos nvarchar(256) NOT NULL, **idEmpresa int NOT NULL**. La columna `Empresa` (nvarchar) que tenía el modelo NO existe en la BD.

## Cambios
### DPI\DPI.edmx (a mano, los 3 bloques)
- SSDL: propiedad `idProyecto` (int, NOT NULL) en las 7 tablas; EntityType + EntitySet `Proyecto`; Parametros: clave `idProyecto`, eliminado `id`; qArticulo/qRowData: `idProyecto` como primera propiedad y en la clave inferida, y añadido a su DefiningQuery; 7 Association/AssociationSet FK_*_Proyecto.
- CSDL: lo mismo (Proyecto con idProyecto Identity, idUsuario String MaxLength 256 Unicode); navegación `Proyecto` en las 7 entidades dependientes y en Proyecto las 7 inversas.
- MSL: ScalarProperty idProyecto en los 9 mapeos, EntitySetMapping de Proyecto, quitado `id` de Parametros.
- Asociaciones: Proyecto 1 -> * para Articulo, RowData (OnDelete Cascade), y Pedido, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20 (sin OnDelete, igual que la BD: NO_ACTION).
- **Decisión Parametros**: como la PK de Parametros es `idProyecto` y a la vez FK, la relación es **Proyecto 1 : 0..1 Parametros** (es lo que generaría el diseñador); OnDelete Cascade. Navegación `Proyecto.Parametros` es una referencia (no colección).
- ImportProgress no estaba en el modelo: se deja fuera.
- El diagrama del edmx está en `DPI.edmx.diagram` (el bloque `<Diagrams>` del .edmx está vacío): añadida la forma de Proyecto y los 7 AssociationConnector.

### Clases T4 (mismo estilo que Model1.tt: sin BOM, CRLF)
- Articulo, Pedido, RowData, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20: `public int idProyecto` tras las escalares + `public virtual Proyecto Proyecto`.
- Parametros: quitado `id`; añadido `idProyecto` y `virtual Proyecto Proyecto`.
- qArticulo, qRowData: `idProyecto` como primera propiedad.
- Nuevo `DPI\Proyecto.cs` (7 columnas, colecciones inicializadas en el constructor, `Parametros` como referencia).
- `Model1.Context.cs`: `public virtual DbSet<Proyecto> Proyecto`.

### Usuarios
- `Usuarios.edmx`: `Empresa` (nvarchar 256) sustituida por `idEmpresa` (SSDL int NOT NULL, CSDL Int32 NOT NULL, MSL). Nombre/Apellidos ya estaban y coinciden con la BD.
- `AspNetUsers.cs`: `public string Empresa` -> `public int idEmpresa`. Ningún código usaba `.Empresa` (grep).

### Nuevos
- `DPI\Models\IDeProyecto.cs` (namespace DPI) y `DPI\Models\ProyectoPartials.cs` (partial de las 9 clases implementando IDeProyecto). Namespace de las generadas comprobado: `DPI`.
- `DPI.csproj`: Compile de Models\IDeProyecto.cs, Models\ProyectoPartials.cs y Proyecto.cs (DependentUpon Model1.tt).

### Pruebas
- `DPI.Tests\ModeloEfTests.cs`: `ContextoExponeProyecto` [BD], `UsuariosExponeIdEmpresa` [BD], `ParametrosTieneClaveIdProyecto` (metadata CSpace y SSpace: clave única idProyecto, sin `id`; y la clase no tiene `id`), `ProyectoNoTieneCerrado` (propiedades exactamente las 7; sin `cerrado`), `EntidadesImplementanIDeProyecto`, `IdaYVueltaProyectoArticuloYVistas` [BD] (TransactionScope sin Complete: inserta Proyecto + Articulo + RowData, lee Articulo por idProyecto, consulta qArticulo y qRowData con Where(idProyecto); al final comprueba con un contexto nuevo que no queda el proyecto).
- `DPI.Tests.csproj`: referencias EntityFramework y EntityFramework.SqlServer (HintPath ..\packages\EntityFramework.6.2.0\lib\net45\, Private=True), System.Transactions, Compile ModeloEfTests.cs. `packages.config`: EntityFramework 6.2.0.
- `DPI.Tests\app.config`: sección `<entityFramework>` con provider SqlClient (copiada de Web.config) y algunos bindingRedirects de Web.config (Newtonsoft.Json, Mvc, WebPages, Helpers, Owin, Owin.Security, ComponentModel.Annotations). La configSection y las cadenas `res://*/DPI.csdl|...` ya existían.

### Parches a código existente
La web compiló sin tocar controladores. **Corrección (Fix round 1):** la afirmación original "nada referenciaba `Parametros.id`" era FALSA: `Views\Parametros\Index.cshtml` usaba `model.id` y `id:` en su JS (no detectado porque MvcBuildViews=false). Corregido en Fix round 1. `AspNetUsers.Empresa` sí no tenía usos.

## TDD
RED (MSBuild DPI.Tests.csproj, antes de tocar el modelo):
```
ModeloEfTests.cs(20,35): error CS1061: "DPIEntities" no contiene una definición para "Proyecto" ...
ModeloEfTests.cs(21,44): error CS1061: "Articulo" no contiene una definición para "idProyecto" ...
ModeloEfTests.cs(32,47): error CS1061: "AspNetUsers" no contiene una definición para "idEmpresa" ...
ModeloEfTests.cs(66,34): error CS0246: ... 'Proyecto' no se encontró ...
ModeloEfTests.cs(77,38): error CS0246: ... 'IDeProyecto' no se encontró ...
(+ errores análogos para RowData/qArticulo/qRowData.idProyecto)
```
GREEN:
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m
  DPI -> D:\DESARROLLO\DPI\DPI\bin\DPI.dll
  DPI.Tests -> D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll
exit=0   (sin errores ni advertencias filtradas)

vstest.console.exe D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll
  Correctas ContextoExponeProyecto [6 s]
  Correctas UsuariosExponeIdEmpresa [763 ms]
  Correctas ParametrosTieneClaveIdProyecto [58 ms]
  Correctas ProyectoNoTieneCerrado [2 ms]
  Correctas EntidadesImplementanIDeProyecto [< 1 ms]
  Correctas IdaYVueltaProyectoArticuloYVistas [1 s]
  Correctas EnsambladoDpiCarga [< 1 ms]
Pruebas totales: 7  Correcto: 7
```
BD tras las pruebas:
```
proy art rd par ped identProy
0    0   0  0   0   20
```
(sin filas; el rollback consume valores de identidad de Proyecto, que no se recuperan: es inocuo).

## Autorrevisión
- Completitud: 9 entidades/vistas con idProyecto, Proyecto + DbSet, Parametros con clave idProyecto, 7 asociaciones con cascada solo donde la BD la tiene, Usuarios con idEmpresa, interfaz y partials, csproj, pruebas.
- El EDMX se valida en compilación (EntityDeploy, ValidateOnBuild) y en ejecución (las pruebas cargan la metadata y consultan todas las piezas implicadas).
- YAGNI: no se añadió ImportProgress ni código de controladores.

## Preocupaciones / notas
- `Proyecto.idUsuario` en la BD es nvarchar(256) (el brief dice nvarchar(128)); el modelo sigue a la BD (256).
- `AspNetUsers.Empresa` del modelo antiguo no existía en la BD; se ha reemplazado por `idEmpresa int` (no nullable, como la columna). Cualquier consulta previa a AspNetUsers con el modelo viejo habría fallado.
- Incidente durante el trabajo: un comando PowerShell mío dejó `DPI\Usuarios.edmx` vacío (solo BOM); lo restauré inmediatamente desde `D:\Copia_Seguridad\DPI_snap\3\DPI\Usuarios.edmx` (fecha 2019, idéntico al leído al inicio) y después apliqué el cambio. Compilación y pruebas lo confirman.
- Verificación manual pendiente: en VS, "Actualizar modelo desde la base de datos" no debería proponer cambios (no se puede abrir el diseñador aquí).
- Las navegaciones nuevas `Proyecto` en las entidades añaden ciclos de objeto (ya existían Articulo<->Pedido); si algún código serializa entidades con proxies a JSON, revisarlo en tareas posteriores.

## Fix round 1

### Cambios
- IMPORTANT 1: `DPI\Views\Parametros\Index.cshtml`:
  - `@Html.HiddenFor(model => model.id)` -> `@Html.HiddenFor(model => model.idProyecto)` con el comentario Razor `@* idProyecto solo informativo: el servidor lo toma siempre de la sesión, nunca del cliente. *@`.
  - JS de `guardarParametros()`: `id: $('#id').val(),` -> `idProyecto: $('#idProyecto').val(), // no fiable: el servidor usa el proyecto de la sesión`.
- Búsqueda exhaustiva de otros usos de `.id` de Parametros (Grep `\.id\b|\bid\s*:` en Views\**\*.cshtml, Scripts\DPI\*.js y en todos los .cs de Controllers, Models, Models\Validators y DAL, sin bin/obj ni _bak_accesos): los únicos resultados son `Articulo.id`/`qArticulo.id` (ordenaciones, diccionarios, `item.id` en Articulo/Index, Articulo/Resumen, Warehouse/Ubicaciones), `Sistemas.id` (AccountController), ids de importación/optimización en llamadas AJAX (`data: { id: importId }`, `{ id: optimizationId }`) e ids de tareas en Warehouse/Actualizar. Ninguno es de Parametros. ParametrosController, RowDataController, WarehouseController, clsIndicadores, BackgroundService y ParametrosValidator usan solo campos de parámetros, no `id`. Scripts\DPI no menciona Parametros.
- MINOR 1: `DPI.Tests\DPI.Tests.csproj`: restaurado el espacio en `Microsoft.VisualStudio.TestPlatform.TestFramework, Version=14.0.0.0` (lo perdí al hacer la edición de las referencias EF).

### Compilación de vistas
`MSBuild D:\DESARROLLO\DPI\DPI\DPI.csproj -nologo -v:m -p:MvcBuildViews=true` -> falla con un único error (aspnet_compiler se detiene en el primer lote que falla):
```
...App_Web_2lsxfg2b.1.cs(31): error CS0246: The type or namespace name 'DimPasi' could not be found  (Views\Proyecto\InformeXpl_pdf.cshtml: @model DimPasi.Proyecto)
```
Como ese error tapa el resto, compilé una copia temporal del sitio (scratchpad, sin obj/_bak_accesos/Content\Files, sin los .edmx de la raíz para que no se cargue EntityDesignerBuildProvider) con `aspnet_compiler.exe -v /DPI -p <copia>`, excluyendo uno a uno los lotes que fallaban. Errores restantes, todos preexistentes y ajenos a Parametros/id:
1. `Views\Proyecto\*` (InformeXpl_pdf.cshtml): CS0246 'DimPasi' (vistas antiguas, Tarea 10).
2. `Views\Warehouse\Comparativa.cshtml`: CS0234 'vmComparativaDistancias' does not exist in the namespace 'DPI.ViewModel'.
3. `ChartArrayBasic.cshtml` (raíz del sitio): CS1525 Invalid expression term ','.
Excluidos esos tres: `OK: compilacion de vistas sin errores` (exit 0), con Views\Parametros\Index.cshtml incluida. Ningún error menciona Parametros ni `id`.
Control negativo: con `model => model.id` repuesto en la copia, la compilación falla con
```
Views\Parametros\Index.cshtml(10): error CS1061: 'Parametros' does not contain a definition for 'id' ...
```
y al restaurar la versión corregida vuelve a exit 0. Así que la comprobación sí cubre la vista. Copia temporal borrada después.

### Verificación final
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m
  DPI -> D:\DESARROLLO\DPI\DPI\bin\DPI.dll
  DPI.Tests -> D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll
exit=0

vstest.console.exe D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll
  Correctas ContextoExponeProyecto [4 s]
  Correctas UsuariosExponeIdEmpresa [804 ms]
  Correctas ParametrosTieneClaveIdProyecto [14 ms]
  Correctas ProyectoNoTieneCerrado [9 ms]
  Correctas EntidadesImplementanIDeProyecto [< 1 ms]
  Correctas IdaYVueltaProyectoArticuloYVistas [1 s]
  Correctas EnsambladoDpiCarga [< 1 ms]
Pruebas totales: 7  Correcto: 7

BD: proy=0 art=0 rd=0 (sin filas de prueba)
```
