# Oleada única de correcciones tras la revisión final

Estado: DONE_WITH_CONCERNS (ver "Dudas / desviaciones").
Base de comparación: instantánea `D:\Copia_Seguridad\DPI_snap\10`.

## Resumen de cambios

| # | Corrección | Archivos |
|---|---|---|
| I1 | Status/Pause/Resume/Detener atados al proceso del proyecto activo; clave `optimizationId_<idProyecto>`; consulta inicial siempre al servidor | `DPI\Controllers\WarehouseController.cs`, `DPI\Views\Warehouse\Ubicar.cshtml`, `DPI\Models\Clases\BackgroundService.cs` (guardas en `ActualizarBD`), pruebas en `DPI.Tests\ControladoresTests.cs` |
| I2 | Salvaguarda `ConfirmarVaciado` en la migración + guía de despliegue | `SQL\2026-12-18_proyectos.sql`, `SQL\LEEME_despliegue_proyectos.md` (nuevo) |
| m1 | Comentarios de defaults de Parametros corregidos (BD 0/1/1; proyecto nuevo 63/30/100 por `ParametrosPorDefecto`) | `SQL\2026-12-18_proyectos.sql` |
| m2 | Login correcto: `ProyectoSesion.Cerrar(Session)` antes de fijar `idUsuario` | `DPI\Controllers\AccountController.cs` |
| m3 | XSS: descripciones/códigos de artículos y líneas de RowData pintados como texto | `Views\Warehouse\Ubicar.cshtml` (nodos jQuery `.attr/.text`), `Views\Articulo\Index.cshtml` (`escaparHtml`), `Views\RowData\Index.cshtml` (`escaparHtml` en la plantilla literal; hallado en la revisión de vistas) |
| m4 | `@rutaArchivo nvarchar(255)` -> `nvarchar(400)` | `SQL\2026-12-18_proyectos_sp.sql` |
| m5 | Eliminados `SqlQuery`, `CollectionFromSql` (x2), `GetDataRow` y `ExecuteStoreCommand(string)` (sin uso) | `DPI\DAL\Repositorios\UnidadTrabajoDPI.cs` |
| m6 | `ArchivosImportacion.LimpiarHuerfanos(carpeta, antiguedad)` + llamada en `Application_Start` (Content/Files, 1 h) | `DPI\Models\Clases\ArchivosImportacion.cs`, `DPI\Global.asax.cs`, pruebas en `DPI.Tests\ProcesosTests.cs` |

No hay ficheros .cs nuevos (pruebas añadidas a clases existentes), así que no cambia ningún .csproj. `SQL\` no está en
ningún .csproj (el LEEME no se registra).

## IMPORTANT 1: control y sondeo atados al proceso/proyecto

Servidor (`WarehouseController`):
- `ProcesoAjeno()` -> `Json(new { success = false, message = "El proceso pertenece a otro proyecto o ya no existe. Recargue la pagina." }, AllowGet)`.
- `EsElProcesoEnCurso(servicio, id)`: id no vacío y igual a `GetOptimizationStatus().Id` del servicio del proyecto
  activo (`GeneticAlgorithmService.Para(Db.IdProyecto)`, proyecto de sesión validado por `[ProyectoActivo]`).
- `PauseOptimization(id)`, `ResumeOptimization(id)`, `DetenerOptimizacion(id)`: si no es el proceso en curso -> `ProcesoAjeno()`
  sin tocar nada (Detener mantiene el 400 previo si el id viene vacío).
- `OptimizationStatus(id)`: sin id = estado del proyecto activo (lo usa la carga de Ubicar) e incluye `id` del proceso en
  curso; con id = solo si es el del proceso en curso o, sin proceso en curso, el del último terminado
  (`GetLastOptimizationResult().Id`, null tolerado por la ventana entre `RunOptimization` y `OnProcessStopped`); si no ->
  `ProcesoAjeno()`. Además: la rama "en curso" se toma ya con `status != null` (antes exigía `MaxGlobalValues != null`,
  con lo que un proceso recién lanzado se veía como "No iniciado"/"Completado" del anterior) y devuelve
  `maxGlobalValues ?? []`.
- `GeneticAlgorithmService.ActualizarBD` (usado al pausar): `maxValues` null -> lista vacía (pausa antes de la primera
  generación lanzaba NRE con el token ya pausado) e `inc` sin dividir por cero si el proyecto no tiene artículos
  candidatos. Necesario para probar la pausa con el id correcto y defecto real.

Vista (`Ubicar.cshtml`):
- `claveOptimizacion = 'optimizationId_' + '@(System.Web.HttpUtility.JavaScriptStringEncode(Convert.ToString(ViewBag.idProyecto)))'`
  (Razor además lo codifica en HTML); variable `idOptimizacion` con el id seguido por la página.
- Al cargar: `checkAlgorithmStatus()` consulta SIEMPRE `OptimizationStatus` sin id; si hay `result.id` y no está
  "Completado" guarda el id en la clave del proyecto y retoma el sondeo (botón Continuar solo si "Pausado").
- Sondeo, Detener: si la respuesta trae `success === false` -> `procesoAjeno()` (borra la clave, muestra el mensaje,
  desactiva botones, deja de sondear). Pausar/Continuar envían `{ id: idOptimizacion }`.
- No queda ninguna referencia a la clave global `optimizationId`.

## IMPORTANT 2: salvaguarda de la migración

Desviación necesaria respecto al brief: `:setvar ConfirmarVaciado NO` como valor por defecto NO funciona porque en sqlcmd
`:setvar` tiene prioridad sobre `-v` (comprobado):

```
:setvar ConfirmarVaciado NO / SELECT N'$(ConfirmarVaciado)'
sqlcmd ... -i t.sql                        -> NO
sqlcmd ... -v ConfirmarVaciado=SI -i t.sql -> NO   (¡la confirmación se pierde!)
```

Solución aplicada (comprobada con -b y sin -b, con y sin -v):
```sql
:on error ignore
EXEC sys.sp_set_session_context @key = N'DPI_ConfirmarVaciado', @value = N'$(ConfirmarVaciado)';
GO
:on error exit
... lote principal: lee SESSION_CONTEXT(N'DPI_ConfirmarVaciado') = N'SI'
```
Sin `-v`, sqlcmd avisa "No se definió la variable de script 'ConfirmarVaciado'", deja el texto literal (≠ 'SI') y, por el
`:on error ignore` de ese primer lote, no termina aunque se use `-b`; después `:on error exit` restablece la parada en
error. SSMS sin modo SQLCMD: el script no es válido (las líneas `:on error` dan error de sintaxis y el lote principal no
se ejecuta); documentado en el LEEME que hay que activar el modo SQLCMD (y `:setvar ConfirmarVaciado SI` como primera
línea para confirmar).

Guardia en el lote principal, dentro del TRY y ANTES de `BEGIN TRANSACTION`: para cada una de las 8 tablas
(`COL_LENGTH(..., 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM ...)`) acumula el nombre; si hay alguna y no se confirmó,
`THROW 50001` con el mensaje pedido (lista de tablas incluida). El CATCH existente lo re-lanza como
"Migracion fallida (revertida): ..." (exit 1 con -b).

### Prueba en BD temporal (procedimiento exacto)

Script: `C:\Users\azael\AppData\Local\Temp\claude\s\685610741957\scratchpad\mig\prueba.sh` (bash; `trap` de limpieza en EXIT).
1. `RESTORE DATABASE [DPI_prueba_migracion] FROM DISK='D:\Copia_Seguridad\DPI_previo_proyectos.bak' WITH MOVE 'UbicacionAlmacenAG' TO '...\MSSQL\DATA\DPI_prueba_migracion.mdf', MOVE 'UbicacionAlmacenAG_log' TO '...\DATA\DPI_prueba_migracion_log.ldf', RECOVERY`
   (RESTORE crea la BD; no hizo falta `CREATE DATABASE` ni insertar filas: el backup ya trae datos).
2. Caso 1 (esquema antiguo con datos): sin variable -> aborta; `-v ConfirmarVaciado=NO` -> aborta; `-v ConfirmarVaciado=SI`
   -> migra; otra vez sin variable y otra con SI -> idempotente; script de SP sobre el esquema migrado -> exit 0.
3. Caso 2: nueva restauración, `DELETE` de las 8 tablas, sin variable -> migra sin pedir nada; repetir -> idempotente.
4. Limpieza: `ALTER DATABASE ... SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE` (borra .mdf/.ldf); comprobado
   que no queda la BD ni ficheros `*prueba_migracion*` en DATA. La BD `DPI` no se tocó con este script.

Salida (abreviada solo en columnas; literal):
```
tabla_Proyecto tablas_con_idProyecto Pedido Calc RelMixtas Top20 RowData Articulo Parametros ImportProgress
NULL 0 0 0 347 376 196579 1884 1 1
## 1a. Sin variable: debe ABORTAR sin cambios
No se definio la variable de script 'ConfirmarVaciado'.
Mensaje 50000, Nivel 16, Estado 1, Servidor MSI, Linea 166
Migracion fallida (revertida): El script vacia las tablas de datos de DPI la primera vez. Hay datos en IndicadoresRelMixtas, IndicadoresTop20, RowData, Articulo, Parametros, ImportProgress. Haga copia de seguridad y vuelva a ejecutar con la variable ConfirmarVaciado=SI: sqlcmd -v ConfirmarVaciado=SI ...
exit=1
NULL 0 0 0 347 376 196579 1884 1 1
## 1b. Con ConfirmarVaciado=NO: debe ABORTAR sin cambios
(mismo mensaje) exit=1
NULL 0 0 0 347 376 196579 1884 1 1
## 1c. Con ConfirmarVaciado=SI: migra
exit=0
1618104805 8 0 0 0 0 0 0 0 0
## 1d. Segunda ejecucion sin variable (ya migrado): idempotente, exit 0
No se definio la variable de script 'ConfirmarVaciado'.
exit=0
## 1e. Tercera ejecucion con -v SI: idempotente
exit=0
1618104805 8 0 0 0 0 0 0 0 0
## 1f. Script de SP sobre el esquema migrado
exit=0
(nueva restauración + DELETE de las 8 tablas)
NULL 0 0 0 0 0 0 0 0 0
## 2a. Tablas vacias, sin variable: migra sin pedir nada
exit=0
1618104805 8 0 0 0 0 0 0 0 0
## 2b. Repetir: idempotente
exit=0
== LIMPIEZA: DROP DATABASE
bds_prueba 0
ficheros temporales: ninguno
```

## MINOR 4: firma del SP en la BD real

```
sqlcmd -S localhost -E -C -d DPI -b -i 2026-12-18_proyectos_sp.sql   (x2) -> exit=0, exit=0
sys.parameters de dbo.sp_ImportarRowDataDesdeCSV:
@idProyecto int 4 / @rutaArchivo nvarchar 800 (= nvarchar(400)) / @formatoArchivo nvarchar -1
```
Ninguna prueba dependía de 255.

## MINOR 5: búsqueda de usos

`Grep "\.SqlQuery\b|CollectionFromSql|ExecuteStoreCommand|GetDataRow"` en todo `D:\DESARROLLO\DPI` (*.cs, *.cshtml):
solo `ctx.Database.SqlQuery` de EF en pruebas (otra API) y `ExecuteStoreCommand(string, params object[])` en
`ArticuloController.cs:223` y `BackgroundService.cs` (x2), todas con parámetros: esa sobrecarga se conserva. Eliminados
`ExecuteStoreCommand(string)`, `SqlQuery`, ambos `CollectionFromSql` y el auxiliar privado `GetDataRow`.

## MINOR 3: revisión de vistas

Búsqueda de `.html(`, `innerHTML`, `.append(`, `${`, `Html.Raw`, `html: true`/`data-html` en `Views`:
- Corregidos: `Ubicar.cshtml` (tabla de máximos), `Articulo\Index.cshtml:194`, `RowData\Index.cshtml:140-144`
  (plantilla literal con pedido/codProd del CSV).
- Sin riesgo: `RowData\Datos.cshtml:174` y `RowData\Relaciones.cshtml:235` insertan vistas parciales Razor (codifican);
  `Warehouse\Actualizar.cshtml` solo inserta iconos fijos; no hay `Html.Raw` ni tooltips con HTML; Parametros sin casos.
- `escaparHtml` se reutiliza de `DPI-project.js` (el bundle `~/bundles/DPI` = `Scripts/DPI/DPI*` lo carga en el layout
  antes de `RenderSection("scripts")`), sin duplicarla.

## Pruebas (TDD)

Nuevas (7): en `ControladoresTests` sección I — `Warehouse_IdDeOtroProyecto_StatusPauseResumeDetener_RespondenAjenoSinTocarProcesos`,
`Warehouse_Status_SinProcesoEnCurso_ConIdAntiguo_RespondeAjeno`, `Warehouse_Status_SinId_DevuelveElProcesoDelProyectoActivoConSuId`,
`Warehouse_StatusResumeDetener_ConElIdCorrecto_Funcionan`, `Warehouse_Pause_ConElIdCorrecto_PausaElProceso` [BD, proyecto
ficticio sin filas]; en `ProcesosTests` — `LimpiarHuerfanos_BorraSoloLosDelPatronYViejos`, `LimpiarHuerfanos_CarpetaInexistenteONula_NoLanza`.
Dobles a mano existentes (`SesionFalsa`, `HttpContextFalso`); procesos reales de `GeneticAlgorithmService` en proyectos
ficticios 1999990001/1999990002 arrancados con `StartProcess(ct => ct.WaitHandle.WaitOne())` y detenidos/quitados en finally.

RED (con un `LimpiarHuerfanos` vacío para que compilara; antes no compilaba: CS0117):
```
vstest DPI.Tests.dll /Tests:Warehouse_,LimpiarHuerfanos
Con error Warehouse_IdDeOtroProyecto_...: Se esperaba <False>, pero es <(null)>.
Con error Warehouse_Status_SinProcesoEnCurso_ConIdAntiguo_RespondeAjeno: Se esperaba <False>, pero es <(null)>.
Con error Warehouse_Status_SinId_DevuelveElProcesoDelProyectoActivoConSuId: Se esperaba <guid>, pero es <(null)>.
Con error Warehouse_StatusResumeDetener_ConElIdCorrecto_Funcionan: Se esperaba <guid>, pero es <(null)>.
Con error Warehouse_Pause_ConElIdCorrecto_PausaElProceso: Error al pausar la optimización: Intento de dividir por cero.
Con error LimpiarHuerfanos_BorraSoloLosDelPatronYViejos: casa y es viejo: se borra
Correctas LimpiarHuerfanos_CarpetaInexistenteONula_NoLanza
Pruebas totales: 7  Correcto: 1  Incorrecto: 6
```
GREEN:
```
Pruebas totales: 7  Correcto: 7
```
Completo:
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m  -> DPI -> ...\DPI.dll ; DPI.Tests -> ...\DPI.Tests.dll (0 errores)
vstest D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll -> Pruebas totales: 91  Correcto: 91
```
Vistas: `aspnet_compiler -v /temp -p <copia de DPI sin _bak_accesos, obj, *.edmx, Ayuda>` -> exit 0 (control: un error
inyectado en la copia de Ubicar.cshtml da CS0029, así que las vistas sí se compilan). Copia borrada.

## Verificaciones de entrega

- BD real `DPI`: Proyecto 0 filas, las 8 tablas 0 filas, ninguna fila de los proyectos ficticios; solo existe la BD `DPI`
  (la temporal eliminada).
- `Content\Files`: solo los ficheros previos del usuario (ninguno casa con `^\d+_[0-9a-f]{32}_`, así que la limpieza de
  arranque no los toca). Carpetas temporales de prueba `dpi_t8_*`: 0.
- Finales de línea/BOM respetados: recuento de bytes CR/LF por fichero frente a la instantánea 10 (los CRLF siguen CRLF,
  los LF siguen LF, `WarehouseController.cs` conserva sus 3 CR sueltos) y `diff` contra la instantánea muestra solo los
  bloques de esta oleada en cada fichero tocado.

## Autorrevisión

- Completitud: los 2 Important y los 6 Minor hechos; restricciones respetadas (sin GRANT, sin antiforgery, sin tocar menú,
  `_bak_accesos`, bloques comentados ni `_lastOptimizationResult`).
- `AccountController` (m2) sin prueba automática: el login necesita `UserManager`/OWIN; cambio de una línea revisado a mano.
- Comprobación + acción en Pause/Resume/Detener no es atómica (otro proceso podría arrancar entre ambas); el riesgo es
  mínimo (el mismo proyecto no puede tener dos optimizaciones) y no empeora lo anterior.

## Dudas / desviaciones

1. `:setvar ConfirmarVaciado NO` del brief no sirve (prioridad de `:setvar` sobre `-v`, comprobada); se usa
   `:on error ignore` + `SESSION_CONTEXT`. Efecto: sin `-v` aparece el aviso de variable no definida (inofensivo, documentado).
2. Cambio fuera de la lista estricta: guardas en `GeneticAlgorithmService.ActualizarBD` (NRE / división por cero al pausar)
   y la rama "en curso" de `OptimizationStatus` sin exigir `MaxGlobalValues`; ambos necesarios para el comportamiento
   pedido (retomar sondeo al cargar, pausar con el id correcto).
3. XSS adicional corregido en `RowData\Index.cshtml`. No revisados (fuera de las vistas indicadas): los diálogos de
   `DPI-common.js` que pintan `content: message` con mensajes del servidor como HTML.
