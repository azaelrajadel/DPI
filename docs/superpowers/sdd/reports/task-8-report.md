# Informe Tarea 8: procesos por proyecto y ficheros

Status: DONE_WITH_CONCERNS (ver "Dudas / preocupaciones": permiso BULK del login `dpi`)

## Que se hizo

### Nuevos
- `DPI\Models\Clases\GestorProcesos.cs`
  - `GestorProcesos<T>` (`ConcurrentDictionary<int,T>`): `Para(id, fabrica)` (GetOrAdd), `Buscar(id)` (null si no existe, no crea), `Existe`, `Quitar`.
  - `LimiteOptimizaciones` (static): `Maximo` (appSetting `DPI.MaxOptimizaciones`, por defecto 2, ignora valores no validos o <= 0), `TryReservar(id)` (false si esta lleno o el proyecto ya tiene plaza), `Liberar(id)` (idempotente). HashSet con lock.
- `DPI\Models\Clases\ArchivosImportacion.cs`
  - `RutaTemporal(carpeta, idProyecto, nombreOriginal)` = `<carpeta>\<id>_<guid N>_<nombre saneado>`. Saneado: solo la parte tras el ultimo `\` o `/`, caracteres no validos -> `_`, `..` colapsado, sin puntos ni espacios en los extremos, maximo 100 caracteres (conserva la extension), vacio -> `archivo`. Comprobacion final: el directorio de la ruta completa tiene que ser `carpeta` (si no, lanza).
  - `Eliminar(ruta)`: no lanza si no existe (ni con null o vacio). Los errores de E/S se registran con Trace y no se propagan, para no tapar el error de la importacion en un finally.
  - `Usar(ruta, Action<string>)`: ejecuta y elimina el fichero en finally.
- `DPI\Models\Clases\ProyectoOcupado.cs` (antes un stub): `Hay(id)` = optimizacion, importacion de maestro o importacion de RowData del proyecto en curso (`BackgroundProcessBase.EnCurso`). La actualizacion de tablas no cuenta: son peticiones sincronas sin estado en memoria (ruling: "si es un proceso con estado").
- `DPI.Tests\ProcesosTests.cs` (14 pruebas).

### Modificados
- `BackgroundProcessBase.cs`: `public bool EnCurso` (lee `_isRunning` con lock).
- `BackgroundService.cs` (`GeneticAlgorithmService`): `Para(idProyecto)` / `Buscar` (internal) con GestorProcesos y `IdProyecto`; ya no hay `.Instance`. `StartOptimization(Parametros model)` (sin Db): reserva una plaza con `LimiteOptimizaciones.TryReservar`; si no hay plaza devuelve null. Cada ejecucion crea su propia `UnidadTrabajoDPI(IdProyecto)` (using) y libera la plaza en finally (al terminar, cancelar o fallar); si `StartProcess` no arranca, la plaza tambien se libera. `PauseOptimization()` usa una unidad de trabajo propia. `sp_ActualizarUbicaciones @p0, @p1` con `(IdProyecto, ultimaUbicacion)` en los dos sitios.
- `ImportService.cs`: constructor con `idProyecto` y propiedad `IdProyecto`; `CadenaConexion`; `BorrarCalculados(conn, tx)`: `DELETE ... WHERE idProyecto` de CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20 y Pedido.
- `clsIS_Articulo.cs`: `Para(id)` / `Buscar`. La importacion ahora es sincrona dentro del proceso. Antes era una lambda `async` pasada como `Action` (async void): el proceso se daba por "Completado" en el primer await y un error podia tumbar el proceso de trabajo. `ImportarDatos(DataSet, CancellationToken)` (publico, probado): una sola transaccion con BorrarCalculados + `DELETE FROM dbo.Articulo WHERE idProyecto=@idProyecto` + SqlBulkCopy, todo en la misma transaccion, con `idProyecto` como columna mapeada. Sin `TableLock` (la tabla es compartida entre proyectos) y sin `DBCC CHECKIDENT RESEED`. Si salta el indice unico (errores 2601/2627) se lanza `InvalidOperationException`: "El maestro contiene códigos de artículo duplicados: X1. No se ha importado nada; el maestro anterior se mantiene." Ya no hay reflexion sobre `_rowsCopied`. Conserva RowData y Parametros.
- `clsIS_Rowdata.cs`: `Para(id)` / `Buscar`. El servicio se queda con el CSV: `StartImport` lo elimina si no arranca (devuelve null o lanza) y el proceso lo elimina siempre en finally (`ArchivosImportacion.Usar`). Antes del SP, en una transaccion: BorrarCalculados + fila de `ImportProgress` del proyecto a 0 (UPDATE o INSERT). Despues `EXEC dbo.sp_ImportarRowDataDesdeCSV @idProyecto, @rutaArchivo, @formatoArchivo`. Ahora se espera al SP: antes era fire-and-forget y, si el SP fallaba, el sondeo no terminaba nunca. El progreso se sondea cada 2 s con `Task.WaitAny`, y un error del SP llega al estado como "Error: ...". El progreso lee `ImportProgress WHERE idProyecto`.
- `clsIndicadores.cs`: `EXEC dbo.sp_IndicadoresTop20 @idProyecto`; los dos `TRUNCATE TABLE IndicadoresRelMixtas` pasan a `BorrarRelacionesMixtas()` = `DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto=@idProyecto`.
- Controladores (para que compile; la Tarea 9 aplica [ProyectoActivo]). Usan `Db.IdProyecto`, que sale de `ProyectoSesion.IdProyecto(Session) ?? 0`:
  - `ArticuloController`: `IS_Articulo.Para(id)`. `Importar` rechaza con "El proyecto tiene un proceso en curso." si `ProyectoOcupado.Hay` o si StartImport devuelve null. El count de `Index` va con `WHERE idProyecto`, y `EXECUTE TransfRowDataToPedidos @p0` recibe el id.
  - `RowDataController`: `IniciarImportacion` guarda el CSV en `ArchivosImportacion.RutaTemporal(Server.MapPath("~/Content/Files/"), idProyecto, file.FileName)` y lo borra si la importacion no arranca. Tambien rechaza si el proyecto esta ocupado. `GetImportStatus` y `DetenerImportacion` usan `Para(id)`. El count de `Datos` va con `WHERE idProyecto`. Se elimina el metodo muerto `UploadRecordsToDataBase` (tenia `TRUNCATE TABLE RowData` y nadie lo llamaba).
  - `WarehouseController`: `[SessionState(SessionStateBehavior.ReadOnly)]` (antes Disabled). Todos los `GeneticAlgorithmService.Instance` pasan a `Para(Db.IdProyecto)`. `OptimizeWarehouse` rechaza si hay una importacion en curso; si `StartOptimization` devuelve null, responde "Servidor ocupado, vuelva a intentarlo". `TransfRowDataToPedidos`, `sp_ActualizarVentasYPedidos` y `sp_RelacionarProductos` reciben `@idProyecto`. `UbicacionesXLS` carga la plantilla `Content/Files/Ubicaciones.xlsx` (solo lectura) en memoria y genera y sirve el libro desde un stream, sin escribir ningun fichero. El nombre de descarga es `Ubicaciones_<id>.xlsx`.
- `DPI\Web.config`: `<add key="DPI.MaxOptimizaciones" value="2"/>`.
- `DPI\DPI.csproj`: Compile de `GestorProcesos.cs` y `ArchivosImportacion.cs`. `DPI.Tests\DPI.Tests.csproj`: Compile de `ProcesosTests.cs`.
- `DPI.Tests\app.config`: la cadena ADO `DPI` de las pruebas pasa a `Integrated Security=True` (motivo en Dudas).

## Pruebas (TDD)

RED: `MSBuild DPI.sln` fallo al compilar `ProcesosTests.cs`. Extracto:
```
ProcesosTests.cs(26,25): error CS0246: El nombre del tipo o del espacio de nombres 'GestorProcesos<>' no se encontró
ProcesosTests.cs(115,29): error CS0103: El nombre 'ArchivosImportacion' no existe en el contexto actual
ProcesosTests.cs(266,33): error CS0117: 'IS_Articulo' no contiene una definición para 'Para'
ProcesosTests.cs(330,22): error CS1061: "ImportService" no contiene una definición para "EnCurso"
ProcesosTests.cs(355,36): error CS0117: 'IS_RowData' no contiene una definición para 'Para'
ProcesosTests.cs(43,52): error CS0117: 'GeneticAlgorithmService' no contiene una definición para 'Para'
```
Primer GREEN: 61/62. Fallo `ImportarRowData_Correcto...` con "Error: No tiene permiso para utilizar la instrucción de carga masiva." (login `dpi`, ver Dudas). Tras pasar la cadena ADO de pruebas a autenticacion Windows:

```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m   -> DPI.dll y DPI.Tests.dll, 0 errores (solo los 3 avisos CS0168 que ya existian)
vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll
Pruebas totales: 62
     Correcto: 62
```
Pruebas nuevas, todas en verde:
- `GestorProcesos_MismaInstanciaPorProyecto_YDistintaEntreProyectos`, `Servicios_ParaProyecto_UnaInstanciaPorProyecto` (los tres servicios mas `ProyectoOcupado.Hay`, que es false si no hay nada).
- `LimiteOptimizaciones_Maximo2`, con la secuencia exacta del brief. `LimiteOptimizaciones_ReReservarMismoProyecto_False`.
- Foco 2: `RutaTemporal_MismoNombreEnDosProyectos_RutasDistintas`. `RutaTemporal_NombreMalicioso_QuedaDentroDeLaCarpeta`, con `..\..\evil.csv`, `../../evil.csv`, `C:\Windows\evil.csv`, `..`, `...`, vacio, null, `<>|"`, UNC y `C:evil.csv`. `Usar_ElFinallyEliminaElFicheroAunqueLaImportacionLance`. `Eliminar_FicheroInexistente_NoLanza`.
- Foco 4 (BD): `ImportarMaestro_CodigoDuplicado_ErrorLegibleYMaestroAnteriorIntacto`. El error sale del indice unico, no de una comprobacion previa en C#, y la prueba verifica el rollback: siguen A1 y A2 y siguen los calculados. `ImportarMaestro_Correcto_ReemplazaSoloElProyecto_BorraCalculadosYConservaRowData`: el otro proyecto, con el mismo codigo A1, queda intacto.
- RowData (BD + BULK INSERT real en `C:\Users\Public\dpi_test_import`, con FormatFile.xml copiado y la carpeta borrada al final):
  - `ImportarRowData_Correcto_ReemplazaRowData_BorraCalculadosYEliminaElCsv`: 3 filas, calculados borrados, CSV eliminado, ImportProgress del proyecto a 100 y el otro proyecto intacto.
  - `ImportarRowData_ConError_EliminaElCsvYQuedaLibre`: `ProyectoOcupado.Hay` es true durante el proceso y false al terminar; estado "Error..." y CSV eliminado.

Limpieza comprobada al final: todas las tablas (Proyecto, Articulo, RowData, Pedido, ImportProgress, indicadores y CalcIncidenciaConjunta) tienen 0 filas, y no queda la carpeta `C:\Users\Public\dpi_test_import` ni temporales `dpi_t8_*`.

## Busqueda final
`grep -rn "\.Instance\|TRUNCATE\|DELETE FROM" DPI/Controllers DPI/Models DPI/DAL --include=*.cs` (sin bin/obj):
```
DPI/Controllers/ArticuloController.cs:143:        //            DELETE FROM Articulo;                                     (comentado)
DPI/Controllers/RowDataController.cs:134:        //            var importId = IS_RowData.Instance.StartImportExcel(path);  (comentado)
DPI/Controllers/WarehouseController.cs:38:        //    _geneticAlgorithmService = GeneticAlgorithmService.Instance;     (comentado)
DPI/Models/Clases/clsIndicadores.cs:35:        // Borra solo las relaciones mixtas del proyecto (antes TRUNCATE TABLE, ...)  (comentario)
DPI/Models/Clases/clsIndicadores.cs:41:  "DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @idProyecto"
DPI/Models/Clases/clsIS_Articulo.cs:72:  "DELETE FROM dbo.Articulo WHERE idProyecto = @idProyecto"
DPI/Models/Clases/GestorProcesos.cs:9:  /// ... (sustituye a los singleton .Instance) ...                             (comentario)
DPI/Models/Clases/ImportService.cs:31-34: DELETE FROM dbo.{CalcIncidenciaConjunta|IndicadoresRelMixtas|IndicadoresTop20|Pedido} WHERE idProyecto = @idProyecto
DPI/Models/Clases/ImportService.cs:115:  //  ... "TRUNCATE TABLE RowData");                                           (comentado)
```
Todo es codigo comentado o acotado por idProyecto.

## Autorrevision
- Completitud: estan todas las interfaces del brief, mas `Buscar`, `EnCurso` y `Usar`. Los tres `.Instance` desaparecen. Los borrados estan acotados. La importacion de maestro va en una sola transaccion, el progreso es por proyecto, los ficheros tienen nombre unico y se borran en finally, el limite de optimizaciones se libera en finally y el GA usa su propia unidad de trabajo.
- YAGNI: no hay cola ni nada que limpie los gestores (ver Tarea 9). La actualizacion de tablas no se registra como proceso.
- Estilo: UTF-8 con BOM en los .cs editados y nuevos de DPI, finales de linea CRLF y comentarios con tildes.

## Dudas / preocupaciones
1. **Login `dpi` sin permiso de carga masiva.** La web (Web.config, `User ID=dpi`) llama a `sp_ImportarRowDataDesdeCSV`, que usa `OPENROWSET(BULK)` y `BULK INSERT`. El login `dpi` solo tiene `CONNECT SQL`, sin `ADMINISTER BULK OPERATIONS` ni bulkadmin, asi que en este SQL Server la importacion de RowData desde la web falla con "No tiene permiso para utilizar la instrucción de carga masiva". El problema ya existia: no depende de esta tarea y el SP ya hacia BULK INSERT. No he tocado permisos del servidor. Si el usuario lo aprueba, se arregla con `GRANT ADMINISTER BULK OPERATIONS TO dpi;` en master, o con `ALTER SERVER ROLE bulkadmin ADD MEMBER dpi;`. Para poder probar la importacion real, `DPI.Tests\app.config` usa autenticacion Windows en la cadena `DPI` (solo pruebas; la cadena EF `DPIEntities` sigue con `dpi`).
2. He tocado SQL directo de controladores que el plan asigna a la Tarea 9 (los SP de Warehouse y Articulo con `@idProyecto`, los count de Index/Datos, IniciarImportacion y UbicacionesXLS), porque el ruling los incluia y sin `@idProyecto` los SP fallan.

## Para la Tarea 9
- `[ProyectoActivo]` en Articulo, RowData, Warehouse y Parametros. Hoy `Db.IdProyecto` puede ser 0 sin proyecto: una importacion fallaria por FK, pero no hay fuga de datos.
- Quedan por revisar del Paso 2: `ParametrosController` (Index/Guardar), `.Take(12)` / `.Take(5)` sobre `qArticulo` / `qRowData`, `DPIController` y la revision completa con `grep ExecuteStoreCommand|SqlQuery|SqlConnection(`.
- `ArticuloController.GetImportStatus`: lanza NullReferenceException si `status` es null (id ajeno o reinicio del pool). Ya ocurria antes.
- `PlantillaController.ObtenerArchivo(oNombre, ...)`: `Path.Combine` con un nombre del cliente permite path traversal. Ya ocurria antes; conviene sanearlo con `Path.GetFileName` o lista blanca.
- `Indicadores` crea una `UnidadTrabajoDPI` que nadie libera. Ya ocurria antes.
- Opcional: al eliminar un proyecto, quitar sus entradas de los gestores (`GestorProcesos.Quitar`). Hoy quedan instancias inactivas en memoria hasta reciclar el pool.
- `ArticuloController` y `RowDataController` conservan bloques comentados con `DELETE FROM` y `.Instance`; se pueden borrar en la Tarea 10.

## Fix round 1

### Cambios
- **Important (el error legible no llegaba a la vista):**
  - `ArticuloController.GetImportStatus`:
    - Si `status` es null (id desconocido para el proyecto) devuelve `{ success=false, message="No se encontró la importación en curso." }`, sin NullReferenceException.
    - Si el estado empieza por "Error" o es "Cancelado" devuelve `{ success=false, message=status.Status }`. Por ejemplo: "Error: El maestro contiene códigos de artículo duplicados: X1. No se ha importado nada; el maestro anterior se mantiene."
    - "Completado" sigue igual.
    - Todas las respuestas van con `AllowGet`.
  - `Views\Articulo\Index.cshtml`:
    - Con `success=false`, la vista deja de sondear, oculta el progreso, vuelve a mostrar el panel de selección y muestra `response.message` con `alert()`, que es texto plano y no interpreta HTML.
    - Lo mismo al fallar el inicio de la importación y en el callback `error`.
- **Menor 1 (RowData):**
  - `RowDataController.GetImportStatus` ya no devuelve `Json(null)`. Devuelve un `ImportStatus` con "Error: No se encontró la importación en curso."
  - `Views\RowData\Datos.cshtml`: si no hay datos, no hay `Status` o el estado empieza por "Error", deja de sondear. El mensaje va con `.text()` (texto, no HTML). Además borra `importId` de localStorage y vuelve a mostrar el panel de selección.
- **Menor 2 (cancelación del maestro):** `clsIS_Articulo.cs` usa `bulkCopy.WriteToServerAsync(tabla, token).GetAwaiter().GetResult()` dentro de la misma transacción. Si la excepción llega con la cancelación pedida, se relanza como `OperationCanceledException`, así que el estado queda "Cancelado" y se hace rollback. Nuevo `StartImport(DataSet)`, la misma importación con las hojas ya leídas; lo usan las pruebas.
- **Menor 3 (prueba no determinista):** `ImportarRowData_ConError_EliminaElCsvYQuedaLibre` usa ahora un bloqueo controlado. La prueba abre una transacción que inserta la fila de `ImportProgress` del proyecto y la mantiene. El proceso se queda esperando en su primer paso (la actualización o inserción de esa fila), así que `EnCurso` y `ProyectoOcupado.Hay` son true de forma determinista. Después hace rollback, el proceso sigue, falla por el formato inexistente y borra el CSV.
- **Menor 4 (plazas de LimiteOptimizaciones):**
  - `StartOptimization_ServidorLleno_DevuelveNullYNoRetienePlaza`: con el límite lleno, `StartOptimization` devuelve null y no retiene plaza; al liberar otra, `TryReservar` del mismo proyecto es true.
  - `StartOptimization_QueFalla_LiberaLaPlazaAlTerminar`: con proyecto inexistente y model null, la ejecución falla enseguida. Al terminar, `TryReservar` del proyecto es true, y se puede relanzar y vuelve a liberarse.
  - No hay prueba de cancelación. Cancelar exige una optimización real en marcha y la liberación está en el mismo `finally` que cubre la ejecución fallida.
- **Pruebas nuevas de controlador** con doble de sesión en `ProcesosTests.cs`:
  - `GetImportStatus_Articulo_Error_DevuelveSuccessFalseConElMensaje`: duplicado real en BD; `message` contiene "duplicados: X1" y el maestro anterior sigue.
  - `GetImportStatus_Articulo_SinProceso_RespuestaControlada`.
  - `GetImportStatus_Articulo_Completado_IsCompletedTrue`.

### RED
Tras añadir las pruebas y `StartImport(DataSet)`, sin tocar todavía el controlador:
```
vstest ... /Tests:GetImportStatus_Articulo,StartOptimization_,ImportarRowData_ConError
  Con error GetImportStatus_Articulo_Error_DevuelveSuccessFalseConElMensaje
   Error de Assert.AreEqual. Se esperaba <False>, pero es <True>.
  Con error GetImportStatus_Articulo_SinProceso_RespuestaControlada
   Excepción método de prueba ... (NullReferenceException)
  Correctas GetImportStatus_Articulo_Completado_IsCompletedTrue
  Correctas StartOptimization_ServidorLleno_DevuelveNullYNoRetienePlaza
  Correctas StartOptimization_QueFalla_LiberaLaPlazaAlTerminar
  Correctas ImportarRowData_ConError_EliminaElCsvYQuedaLibre
Pruebas totales: 6  Correcto: 4  Incorrecto: 2
```
Las dos de `StartOptimization` ya pasaban: son pruebas de caracterización del código de la ronda anterior.

### GREEN
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m  -> 0 errores (solo los 3 avisos CS0168 que ya existían)
vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll
Pruebas totales: 67
     Correcto: 67
```
Limpieza comprobada: todas las tablas (Proyecto, Articulo, RowData, Pedido, ImportProgress, indicadores y CalcIncidenciaConjunta) tienen 0 filas. No queda `C:\Users\Public\dpi_test_import` ni `%TEMP%\dpi_t8_*`, y `Content/Files` tiene solo los ficheros previos.

Diferido, tal como se indicó: atomicidad de comprobar `Hay` y arrancar entre servicios, transaccionalidad del SP de RowData, `app.config` de pruebas con autenticación Windows y finales de línea de csproj/Web.config.
