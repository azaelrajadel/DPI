# Tarea C: importador del maestro (Excel)

Status: DONE_WITH_CONCERNS (preocupaciones menores, ver el final).

## Qué se hizo
- **Nuevo `DPI\Models\Clases\MaestroExcel.cs`** (clase pura, sin BD; registrada en `DPI.csproj`):
  - `LeerExcel(byte[])`: el mismo lector de antes (`AsDataSet`, `UseHeaderRow = true`), trasladado aquí desde
    `IS_Articulo`. Además guarda en cada hoja (`ExtendedProperties["DPI.FilasExcel"]`) el número de fila REAL de Excel de
    cada fila de datos (`FilterRow` registra `Depth + 1`, siempre devuelve true). Si ExcelDataReader lanza cualquier
    excepción -> `InvalidDataException("El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).")`.
  - `Validar(DataSet)` -> `ValidacionMaestro` (`Articulos`, `Avisos`, `Errores` (10 como máximo), `TotalErrores`,
    `MensajeError` sin el prefijo, `Correcta`). Reglas:
    - Cada hoja por NOMBRE de cabecera (`Caption`, que tiene el texto original): `CodProd`, `Descripcion`/`Descripción`,
      `Peso`, sin mayúsculas y recortando espacios; las columnas extra se ignoran. Una hoja sin columnas o sin ninguna celda
      con dato se ignora; una hoja con datos y sin las tres -> `La hoja «X» no tiene las columnas obligatorias CodProd, Descripcion y Peso.`
    - Filas con las tres columnas vacías o en blanco: se ignoran en cualquier posición.
    - Por fila (primer error de la fila): código recortado 1-50; descripción recortada 1-100; peso: celda numérica o texto
      `^[+-]?[0-9]+(\.[0-9]+)?$` (punto invariante), no negativo (se mira el valor ORIGINAL: -0,3 es error), redondeo
      `MidpointRounding.AwayFromZero` y como mucho `int.MaxValue`. Mensajes exactos de la spec con `Hoja «h», fila n: ...`.
    - Prioridad: hoja sin columnas > errores de fila (10 + `(y N más)`) > `El archivo no contiene artículos.` > duplicados.
    - Duplicados (sin mayúsculas ni espacios finales, entre hojas) antes de abrir la transacción, con el mensaje de siempre.
    - Códigos: recortados; un número entero (|x| < 1e15) sin decimales (`2` -> "2"); el resto como antes con la cultura
      actual (`2,5`, `1E+20`) — M8 se mantiene.
    - Avisos: `{N} artículos tenían un peso con decimales y se han redondeado al entero más próximo.` y
      `{M} artículos han quedado con peso 0.` (solo si > 0). Literal de la spec, también con N = 1 ("1 artículos").
- **`clsIS_Articulo.cs`**: `ImportarDatos` valida TODO con `MaestroExcel.Validar` (si falla: `InvalidOperationException` con
  el mensaje, sin tocar la BD) y después UNA transacción: `BorrarCalculados` + `DELETE Articulo` del proyecto + inserción
  por lotes de 5000 sobre un `DataTable` propio (`codigo, descripcion, peso, idProyecto`) con un `SqlBulkCopy` NUEVO por
  lote, `SqlBulkCopyOptions.CheckConstraints`, mapeo por nombre de destino y `WriteToServerAsync(lote, token)`; commit.
  Cancelación -> `OperationCanceledException` (rollback por `Dispose`). 2601/2627 se conservan como red de seguridad
  (mismo mensaje de duplicados). Cualquier otro error en la fase de BD ->
  `Se ha producido un error durante la importación. {mensaje}`. Ya no escribe `Error durante la importación: ...`: el
  único prefijo es el `Error: ` de `BackgroundProcessBase.RunProcess`. Al terminar deja `TotalLineas` y `Avisos`.
- **`ImportService.cs`** (`ImportStatus` vive aquí, no en BackgroundProcessBase.cs): `string[] Avisos` (vacío por defecto).
- **`ArticuloController.GetImportStatus`**: en `Completado` devuelve también `avisos` (lista vacía si no hay).
- **`Views\Articulo\Index.cshtml`**: panel `#avisosImportacion` debajo de «Total de líneas» que se rellena con
  `$('<p>').text(aviso)` (nunca HTML) y se vacía al empezar otra importación; el `$.alert` de éxito añade (texto fijo)
  «Revise los avisos debajo de la tabla.» si hay avisos. «Total de líneas»: `.val()` -> `.text(Number(total).toLocaleString("de-De"))`.
  La tabla de las 12 primeras ya se actualizaba con `updateTable(response.topArticulos)` (sin cambios). El sondeo sigue
  parando en `Error`/`Cancelado` (rama `success = false`, sin cambios). El input sigue aceptando `.xls, .xlsx, .xlsm`.

## Pruebas (TDD)
- RED: `MaestroExcelTests.cs` escrito primero; con la clase inexistente la solución no compilaba:
  `CSC : error CS2001: No se encontró el archivo de origen '...\Models\Clases\MaestroExcel.cs'`.
  Las pruebas de estructura nuevas contradicen el comportamiento antiguo (mensajes de SQL Server, redondeo al par,
  maestro vaciado con solo cabecera, columnas cruzadas), fijado por las pruebas anteriores que pasaban.
- GREEN: `MaestroExcelTests` 25/25 (sin BD; con DataSets a mano y con xlsx de ClosedXML + `LeerExcel`): cabeceras en otro
  orden/mayúsculas/espacios/`Descripción`, columnas extra, hoja sin columna (con nombre), 2-3 hojas en distinto orden sin
  intercambio, hojas vacías/sin columnas/solo filas vacías ignoradas, filas vacías en cualquier posición, libro sin
  artículos, código/descripción vacíos o largos, peso `abc`/`2,5`/`1e3`/bool/negativo/-0,3/enorme/vacío, texto `2.5`,
  redondeo 0,33/0,5/1,5/2,5/3,5/524,6 y avisos, duplicados `A1`/`a1`/`A1 `/` b1` entre hojas, >10 errores y >10
  duplicados, prioridad de mensajes, fila de Excel real con filas vacías intermedias y finales con formato (xlsx: fila 5 y
  7), cabecera no en la fila 1, no-Excel (texto, vacío, zip truncado).
  Comprobado: ExcelDataReader NO descarta filas vacías intermedias (las añade vacías) ni las iniciales (la fila 1 vacía
  se toma como cabecera -> hoja sin columnas); descarta las finales. `Depth + 1` coincide con la fila de Excel.
- `ImportacionEstructuraTests` (maestro, 19 pruebas) al comportamiento NUEVO y más estrictas: cada caso tiene maestro
  `PREV1`, RowData `PREV` y una fila en cada tabla de calculados; en error se exige estado exacto, `TotalLineas = 0`, sin
  avisos, maestro intacto Y RowData + calculados idénticos; en éxito, maestro del libro, avisos exactos, calculados
  borrados y RowData conservado. Casos: los de antes con los mensajes nuevos; solo cabecera -> error; fila vacía
  intermedia importa; 2.ª hoja `Peso, CodProd, Descripcion` y `Descripcion, CodProd, Peso` importan bien (la prueba
  `DEFECTO` pasa a `Maestro_HojaConColumnasEnOtroOrden_SeImportaBien`); ` C1` ahora es duplicado de `C1` (se recorta);
  >10 errores; no-Excel; `Maestro_ImportacionCorrecta_LaFKSigueDeConfianza` (`FK_Articulo_Proyecto` 0|0 en sys.foreign_keys).
- `ProcesosTests`: `GetImportStatus_Articulo_Completado_IsCompletedTrue` comprueba `avisos` (2 pesos 2,5); nuevas
  `GetImportStatus_Articulo_CompletadoSinAvisos_ListaVacia` y `..._ErrorDeValidacion_MensajeConPrefijoErrorYSinTocarElMaestro`.
  Las de duplicados (`InvalidOperationException`, todo-o-nada) siguen verdes sin cambios.
- Suite completa: `vstest DPI.Tests.dll` -> **Pruebas totales: 198, Correcto: 198** (49 s). `MSBuild DPI.sln` 0 errores,
  sin avisos nuevos en los ficheros tocados.

## Verificaciones
- `sqlcmd ... -b -i SQL\2026-12-23_ajustes_importacion.sql` -> exit 0 («ya son varchar(50): sin cambios»).
  Tras toda la suite: `SELECT name FROM sys.foreign_keys WHERE is_not_trusted=1` -> 0 filas.
- BD: solo el proyecto 1061 (no tocado); 0 filas de otros proyectos en Articulo, RowData y Pedido;
  `C:\Users\Public\dpi_test_import*` no existe.
- Vistas: `aspnet_compiler -v /temp -p <copia de DPI sin obj, _bak_accesos, Ayuda, Content\Files, *.edmx>` -> exit 0;
  control: error inyectado en la copia de `Views\Articulo\Index.cshtml` -> `CS0029` en esa vista. Copia borrada.
- Medición con el maestro real (el libro de maestro de `Content\Files` indicado en el encargo, prueba temporal en un proyecto `__ayuda__`
  eliminado después; la prueba temporal se ha borrado del proyecto): `Completado`, 724 artículos (725 filas con la
  cabecera), con los dos tipos de aviso. Leer + validar: 623 ms la 1.ª vez (arranque en frío de ExcelDataReader), 35-40 ms
  después; importación completa en segundo plano (leer, validar, transacción y espera del sondeo de 100 ms): 426 / 277 / 281 ms.
- Finales de línea/BOM conservados: LF + BOM en `clsIS_Articulo.cs`, `ImportacionEstructuraTests.cs`, `ProcesosTests.cs`,
  csproj; CRLF + BOM en `ImportService.cs`, `ArticuloController.cs`, `Index.cshtml`; los nuevos, LF + BOM.

## Archivos
- Nuevos: `DPI\Models\Clases\MaestroExcel.cs`, `DPI.Tests\MaestroExcelTests.cs`.
- Modificados: `DPI\Models\Clases\clsIS_Articulo.cs`, `DPI\Models\Clases\ImportService.cs`,
  `DPI\Controllers\ArticuloController.cs`, `DPI\Views\Articulo\Index.cshtml`, `DPI\DPI.csproj`,
  `DPI.Tests\DPI.Tests.csproj`, `DPI.Tests\ImportacionEstructuraTests.cs`, `DPI.Tests\ProcesosTests.cs`.

## Autorrevisión y dudas
- Decisiones no fijadas por la spec: (1) peso vacío -> `...: el peso está vacío.` (la spec pide «no vacío» sin dar el
  texto); (2) la descripción también se recorta (no solo el código); (3) un peso negativo se rechaza aunque redondee a 0
  (-0,3); (4) bool/fecha en el peso -> «no es un número»; (5) solo se informa el primer error de cada fila.
- Los avisos usan el literal de la spec en plural también con 1 («1 artículos tenían...»). Si se prefiere singular es un
  cambio de dos líneas en `MaestroExcel.Validar` + pruebas.
- Los códigos decimales siguen dependiendo de la cultura del hilo (como hoy, M8: «2,5» en es-ES).
- Entorno: tras un `MSBuild -t:Rebuild` de la solución, `SixLabors.Fonts.dll` (dependencia de ClosedXML) no se copia a
  `DPI.Tests\bin\Debug` y todas las pruebas que generan xlsx fallan con `FileNotFoundException`. No es de esta tarea (el
  proyecto de pruebas no la referencia; antes estaba en bin de un build anterior). La he copiado de `DPI\bin`; un
  Rebuild limpio la volvería a perder (arreglo posible: referenciar SixLabors.Fonts en `DPI.Tests.csproj`).
- El manual (Tarea E) aún describe el comportamiento antiguo del maestro.

# Fix round 1 + Tarea D

## (I) Arreglos de la Tarea C
1. **SixLabors.Fonts**: `Reference` en `DPI.Tests.csproj` (identidad real `SixLabors.Fonts, Version=1.0.0.0, Culture=neutral,
   PublicKeyToken=d998eea7b14cab13`, HintPath `..\packages\SixLabors.Fonts.1.0.0-beta19\lib\netstandard2.0\...`, Private
   True). No he tocado `DPI.Tests\packages.config`: tampoco lista ClosedXML/OpenXml (el paquete ya está en `packages\` por
   `DPI\packages.config`). Verificación: borro `DPI.Tests\bin\Debug\SixLabors.Fonts.dll` + `MSBuild DPI.Tests.csproj
   -t:Rebuild` -> la DLL vuelve a bin; MaestroExcelTests + `ImportacionEstructuraTests.Maestro_*` 44/44 sin copiar nada
   a mano (y de nuevo al final con la suite completa).
2. **Columnas repetidas** (tras recortar espacios y sin mayúsculas; `Descripcion`/`Descripción` cuentan como la misma):
   `La hoja «{h}» tiene la columna {CodProd|Descripcion|Peso} repetida.` (con el `Error: ` del estado). Se comprueba
   antes que las que faltan; una hoja sin datos se ignora aunque las repita. Pruebas con DataSet y con xlsx (ExcelDataReader
   renombra la 2.ª a `codprod_3`, pero `Caption` conserva el texto y se detecta).
3. **Avisos en singular** con 1: «1 artículo tenía un peso con decimales y se ha redondeado al entero más próximo.» /
   «1 artículo ha quedado con peso 0.»; plural en los demás casos. Pruebas actualizadas (singular, plural y mezcla).
4. Pruebas que faltaban:
   - (a) `Maestro_VariosLotes_10001Articulos` (xlsx de 10.001 filas, 3 lotes): `Completado`, progreso 100,
     TotalLineas = 10.001, muestras en las filas 1, 5.000, 5.001 y 10.001, calculados borrados y RowData conservado.
   - (b) `Maestro_CancelacionDuranteLaInsercion_EstadoAnteriorIntacto`: 150.000 artículos (DataSet), se cancela al pasar
     del 50 % -> `Cancelado`, proyecto libre, maestro `PREV1`, RowData y calculados idénticos a los de antes.
   - (c) `Xlsx_CeldasDeErrorBooleanasYFechas` fija el comportamiento real de ExcelDataReader 3.6: las celdas con error
     (`#N/A`, `#DIV/0!`, fórmula sin valor calculado) llegan como VACÍAS (3.6 no expone el error de la celda): en el
     código -> «el código está vacío», en el peso -> «el peso está vacío»; una fila con las tres en error se ignora como
     vacía. Booleano / fecha / hora llegan como bool / DateTime / TimeSpan: en el peso «el peso «False» / «01/02/2020
     13:05:00» / «1.06:00:00» no es un número»; en el código se guarda su texto con la cultura (`True`,
     `01/02/2020 0:00:00`), igual que antes.
   - `.xls`: ClosedXML solo escribe xlsx, así que generé UNA vez con Excel (COM, ya instalado; Excel cerrado después) el
     recurso incrustado `DPI.Tests\Datos\maestro.xls` (BIFF8, 26 KB; dos hojas, una con las columnas en otro orden y con
     `descripción`, un código numérico, peso 2,5 y 0, una fila vacía intermedia y una Ñ). `Xls_Excel97_SeLeeIgualQueXlsx`:
     mismos artículos, filas de Excel (2, 3, 5 / 2) y avisos que con xlsx. Sin dependencias nuevas en tiempo de prueba.
     (El fichero lleva en sus propiedades el autor de Office de este equipo.)
5. Código muerto: eliminado `UploadRecordsToDataBase` comentado de `ArticuloController.cs` (y su `using ExcelDataReader`
   ya sin uso) y el `StartImportExcel`/`ExecuteNonQuery` comentado de `ImportService.cs` (antiguo lector Excel + su
   `using ExcelDataReader`). Quitado `bulkCopy.BatchSize` en `IS_Articulo` (cada SqlBulkCopy envía un lote de <= 5.000).

## (II) Tarea D
- **D1** `Views\Warehouse\Actualizar.cshtml`: la celda del paso 4 pasa a `id="tabIndicadores"` (el de la tarea) y las dos
  referencias a `#tabIndicaciones` del script se corrigen (la del final sobraba: la tarea ya pinta su check). Prueba
  `Actualizar_IdsDeLaTablaYDelScriptCoinciden`: con expresiones regulares sobre el .cshtml, ids de las `<td>` ==
  ids de las tareas (mismo orden) y todo `$("#tab...")` existe en la tabla.
- **D2** `RowDataController.RenderTableRows`: los dos `catch` pasan por `[NonAction] public static JsonResult
  ErrorAlCargarFilas(Exception)` con `JsonRequestBehavior.AllowGet` y los mensajes de siempre (memoria / inesperado).
  `Views\RowData\Relaciones.cshtml`: en `success`, si llega `{ success:false }` muestra `data.message` con `.text()` y
  oculta la carga; en `error`, `xhr.responseJSON.message` si existe; si no, «Ocurrió un error al cargar los datos.».
  Pruebas: rama de memoria (método estático), rama inesperada real (proyecto sin Parametros -> JsonResult AllowGet con el
  mensaje) y comprobación del script.
- **D3** `WarehouseController.UbicacionesXLS`: plantilla ausente -> `HttpStatusCodeResult(404, "No se encuentra la
  plantilla del informe de ubicaciones.")`; excepción -> `Trace` + `HttpStatusCodeResult(500, "Error al generar el archivo
  Excel: ...")` (una línea, como mucho 200 caracteres). `Views\Warehouse\Ubicaciones.cshtml`: antes de guardar comprueba
  `Content-Type` (`spreadsheetml`) y que el blob no esté vacío; si no, `alert("Ocurrió un error al generar el archivo
  Excel.")` (texto); con 404/500 ya entra en `error`. Pruebas: 404 (MapPath a un fichero inexistente) y 500 (plantilla que
  no es un libro), con dobles hechos a mano.
- **D4** `ActualizarTablaPedidos`: tras el SP cuenta, con la misma conexión ADO y acotado por `idProyecto`, las líneas de
  RowData sin artículo (`NOT EXISTS ... a.codigo = r.codProd`) y devuelve `{ success, descartadas }`.
  `Actualizar.cshtml` guarda el valor del paso 1 y al terminar muestra en `#avisoDescartes` (alert-info bajo la tabla, no
  modal, `.text()`) «N líneas de RowData se han descartado porque su código de producto no está en el Maestro de
  Artículos.» / «1 línea de RowData se ha descartado ...»; con 0 no muestra nada; se oculta al empezar otra actualización.
  Pruebas de BD: maestro A1, A2 + RowData A1, `a1 ` (cruza), A2, ZZ, ZZ, ` A1` -> `descartadas` = 3 y 2 pedidos; otro
  proyecto con 5 líneas ajenas no cuenta (y él mismo da 5); sin descartes -> 0.

## TDD
RED (con un `ErrorAlCargarFilas` provisional con `DenyGet` para que compilase): `CorreccionesMenoresTests`,
`MaestroExcelTests` y maestro de estructura -> 60 pruebas, 45 correctas, 15 con error, todas las nuevas o cambiadas
(ids `tabIndicaciones`, `DenyGet`, sin 404/500, sin `descartadas`, sin columna repetida, plural con 1, scripts sin
comprobar). Las de comportamiento ya correcto (10.001, cancelación, celdas de error/bool/fecha) pasaron a la primera:
fijan comportamiento real. GREEN tras los cambios.

## Verificación final
- `MSBuild DPI.Tests\DPI.Tests.csproj -t:Rebuild` (con la DLL borrada antes) y `MSBuild DPI.sln`: 0 errores, sin avisos
  en los ficheros tocados. `vstest DPI.Tests.dll`: **Pruebas totales: 214, Correcto: 214** (1,1 min).
- `aspnet_compiler -v /temp -p <copia>` -> exit 0; control con errores inyectados en Actualizar, Ubicaciones y
  Relaciones -> `CS0029` (Relaciones.cshtml(295), el primer lote que falla). Copia en el scratchpad (no se pudo borrar aún:
  VBCSCompiler retiene `bin\roslyn`; es del scratchpad, no del proyecto).
- `sqlcmd ... -b -i SQL\2026-12-23_ajustes_importacion.sql` -> exit 0; `is_not_trusted=1` -> 0 filas tras la suite.
- BD: solo el proyecto 1061; 0 filas de otros proyectos en Articulo, RowData, Pedido y CalcIncidenciaConjunta; sin
  `C:\Users\Public\dpi_test_*` ni temporales en `Content\Files`.
- Finales de línea/BOM: LF+BOM `MaestroExcel.cs`, `clsIS_Articulo.cs`, pruebas y csproj; CRLF+BOM `ImportService.cs`,
  `ArticuloController.cs`, `RowDataController.cs` (un `sed -i` lo pasó a LF y lo restauré a CRLF), vistas; 
  `WarehouseController.cs` sigue mixto como estaba (3 CR / 556 LF). Nuevos: `CorreccionesMenoresTests.cs` LF+BOM,
  `Datos\maestro.xls` binario.

## Archivos (esta ronda)
- Nuevos: `DPI.Tests\CorreccionesMenoresTests.cs`, `DPI.Tests\Datos\maestro.xls` (EmbeddedResource).
- Modificados: `DPI.Tests\DPI.Tests.csproj`, `DPI.Tests\MaestroExcelTests.cs`, `DPI.Tests\ImportacionEstructuraTests.cs`,
  `DPI\Models\Clases\MaestroExcel.cs`, `DPI\Models\Clases\clsIS_Articulo.cs`, `DPI\Models\Clases\ImportService.cs`,
  `DPI\Controllers\ArticuloController.cs`, `DPI\Controllers\RowDataController.cs`, `DPI\Controllers\WarehouseController.cs`,
  `DPI\Views\Warehouse\Actualizar.cshtml`, `DPI\Views\Warehouse\Ubicaciones.cshtml`, `DPI\Views\RowData\Relaciones.cshtml`.

## Dudas
- Las celdas con error de Excel se informan como «está vacío» (ExcelDataReader 3.6 no distingue error de vacío); para
  decir «#N/A» haría falta ExcelDataReader 3.7+ (`GetCellError`): no lo he actualizado.
- La prueba de cancelación depende de que la inserción de 150.000 artículos dure más que el sondeo (2 ms); ha pasado
  en todas las ejecuciones, pero en una máquina muchísimo más rápida podría terminar antes de cancelar (el mensaje lo diría).

# Fix round 2

## Important 1: cancelación determinista
- `IS_Articulo` e `IS_RowData`: `internal Action<int, CancellationToken> TrasLote { get; set; }` (null en producción), invocado
  tras cada lote DENTRO de la transacción con el número de lote (1, 2...) y el token; sin gancho no cambia nada.
  `DPI\Properties\AssemblyInfo.cs`: `[assembly: InternalsVisibleTo("DPI.Tests")]` (no existía).
- `Maestro_CancelacionDuranteLaInsercion_EstadoAnteriorIntacto` (15.000 artículos, 3 lotes) y
  `RowData_CancelacionDuranteLaInsercion_EstadoAnteriorIntacto` (15.000 líneas, 3 lotes): el gancho, en el lote 2, señala
  un `ManualResetEventSlim` y espera `token.WaitHandle.WaitOne(30000)`; la prueba espera la señal (60 s máx.), comprueba
  `EnCurso`, llama a `DetenerEjecucion` y verifica `Cancelado`, proyecto libre y maestro/RowData/calculados idénticos
  (y CSV borrado). Sin `Thread.Sleep` ni sondeo por progreso; gancho a null en `finally`.
- 3 ejecuciones seguidas (`/TestCaseFilter:Name~CancelacionDuranteLaInsercion`): 2/2, 2/2, 2/2 (1-3 s cada una).

## Important 2: datos personales en `maestro.xls`
- Regenerado por COM con `Application.UserName = "DPI"` (el nombre de usuario original de Office se guardó y se
  RESTAURÓ en `finally`) y Author, Last Author, Company y Manager vaciados antes de `SaveAs(..., 56)`. Mismos datos
  (hojas, celdas, fila vacía), así que las pruebas del .xls pasan igual.
- Búsqueda de «Azael» y «Rajadel» (Latin-1, UTF-16LE alineado y desalineado) en el .xls fuente y en
  `DPI.Tests\bin\Debug\DPI.Tests.dll` (recurso incrustado, tras el Rebuild): **limpio** en ambos; el registro
  WRITEACCESS ahora dice `DPI`.
- Otros ficheros de la serie: los xlsx de las pruebas se generan en `MemoryStream` (nunca en disco); el único fichero que
  escriben las pruebas nuevas (`mala.xlsx`, texto) va a `C:\Users\Public\dpi_test_corr` y se borra en `Limpiar`. En este
  informe he cambiado la mención al nombre del fichero del maestro real por una descripción.

## Menores
- `UbicacionesXLS`: el 500 lleva el texto fijo ASCII «Error al generar el archivo Excel.» (la excepción va a
  `Trace.TraceError`); prueba ajustada (igualdad exacta). Eliminado el ayudante `DescripcionEstado`.
- `ActualizarTablaPedidos`: el recuento va en `internal static int ContarDescartes(Func<int>)` con su propio try/catch
  (`Trace.TraceError`, devuelve 0). Prueba `ContarDescartes_SiFallaDevuelveCero`. `Actualizar.cshtml`: la rama
  `success:false` oculta el spinner y rehabilita «Iniciar Actualización»; prueba `Actualizar_TareaConError_HabilitaElBoton`
  (regex: 2 ramas, success:false y error).
- `Relaciones.cshtml`: `esRespuestaDeError` acepta `success === false` y `Success === false`; `mensajeErrorFilas` usa
  `message` o `ActionMessage`; en ese caso `return` (no pide más lotes); siempre `.text()`. Prueba reforzada con regex
  (rama de error antes de `$('#tableBody').append(data)`, `.text(`, rama `error` con `xhr.responseJSON`, sin `.html(`).
- `RowDataController.ErrorAlCargarFilas`: `Trace.TraceError` de la excepción antes de responder.
- `Ubicaciones_ElScriptCompruebaLaRespuestaAntesDeDescargar`: regex de la comprobación completa (Content-Type,
  blob vacío, aviso y `return`) y posición anterior a `new Blob(` y `document.createElement('a')`; sin `.html(`.
- `CorreccionesMenoresTests`: los controladores se liberan (`using`; ayudante `ConAlmacen`).
- `DPI.Tests\packages.config`: comentario XML de que ClosedXML/OpenXml/SixLabors.Fonts se restauran desde `DPI\packages.config`.

## TDD
Escribí las pruebas de esta ronda a la vez que los cambios, sin ejecutarlas antes, así que no tengo salida RED propia.
Las de cancelación sustituyen a las antiguas (antes pasaban y dependían del tiempo); las de vista y de 500 endurecen
otras que ya existían.

## Verificación
- `rm -rf DPI.Tests\bin` + `MSBuild DPI.Tests.csproj -t:Rebuild` -> SixLabors.Fonts.dll en bin; `MSBuild DPI.sln` 0
  errores y sin avisos en los ficheros tocados.
- `vstest DPI.Tests.dll` -> **Pruebas totales: 216, Correcto: 216** (58 s); cancelación 3 veces: verde.
- `aspnet_compiler` sobre una copia -> exit 0; control con error inyectado en `Warehouse\Actualizar.cshtml` (línea 153) y en
  `Articulo\Index.cshtml` (229) -> CS0029. Borradas `sitio2` y `sitio3` del scratchpad.
- `sqlcmd ... -b -i SQL\2026-12-23_ajustes_importacion.sql` -> exit 0; `is_not_trusted=1` -> 0 filas. BD: solo el 1061;
  0 filas de otros proyectos en Articulo, RowData, Pedido y CalcIncidenciaConjunta; sin `C:\Users\Public\dpi_test_*` ni
  temporales en `Content\Files`.
- Finales de línea: CRLF+BOM `AssemblyInfo.cs`, `RowDataController.cs`, vistas; LF+BOM `clsIS_Articulo.cs`,
  `clsIS_Rowdata.cs`, pruebas; `WarehouseController.cs` sigue mixto como estaba; `packages.config` LF sin BOM (como estaba).

## Archivos (esta ronda)
`DPI\Properties\AssemblyInfo.cs`, `DPI\Models\Clases\clsIS_Articulo.cs`, `DPI\Models\Clases\clsIS_Rowdata.cs`,
`DPI\Controllers\WarehouseController.cs`, `DPI\Controllers\RowDataController.cs`, `DPI\Views\Warehouse\Actualizar.cshtml`,
`DPI\Views\RowData\Relaciones.cshtml`, `DPI.Tests\ImportacionEstructuraTests.cs`, `DPI.Tests\CorreccionesMenoresTests.cs`,
`DPI.Tests\packages.config`, `DPI.Tests\Datos\maestro.xls` (regenerado), este informe.

# Fix round final

## Important
- **I1 LEEME** (`SQL\LEEME_despliegue_proyectos.md`): §1 ya no pide permisos de servidor; nuevo **§5b**
  (`sqlcmd ... -b -i 2026-12-23_ajustes_importacion.sql` con la web parada por el bloqueo Sch-M; idempotente; ensancha
  `RowData.pedido`/`codProd` a varchar(50) y deja de confianza las FK); **§6** reescrito: `ADMINISTER BULK OPERATIONS`
  ya no hace falta, se recomienda `REVOKE ADMINISTER BULK OPERATIONS FROM [dpi]`, SQL Server ya no lee ficheros de la web
  (los temporales van a `App_Data\Importaciones`; la identidad del pool debe poder escribir en `App_Data`); **§10**
  ampliado (la transacción borra también CalcIncidenciaConjunta, Pedido e indicadores, reinicia ventas/órdenes/
  ubicaciones; el maestro tiene una transacción parecida). `SQL\2026-12-22_permiso_carga_masiva.sql`: cabecera
  «OBSOLETO desde 2026-12-23: NO EJECUTAR» con el REVOKE recomendado (código sin cambios).
- **I2** `IS_RowData`: dentro de la transacción, tras `BorrarCalculados`, `DELETE RowData` +
  `UPDATE dbo.Articulo SET ventas = 0, ordenes = 0, ubicacion = 0 WHERE idProyecto = @idProyecto`. Pruebas:
  `RowData_ImportacionCorrecta_ReiniciaVentasOrdenesYUbicaciones` (antes nivel 3; tras importar 0/0/0 y nivel 1; con
  calculados nuevos nivel 2, no 3), `RowData_ImportacionFallida_NoCambiaVentasNiUbicaciones`, la de cancelación
  comprueba también ventas/ubicaciones intactas, y `Maestro_ImportacionCorrecta_ArticulosSinVentasNiUbicaciones` (el
  maestro ya era coherente: los nuevos artículos toman los DEFAULT 0 de la tabla).

## Menores
- **M1** `IS_RowData.Insertar`: cualquier error que no sea cancelación ni `InvalidDataException` (fichero cambiado) ->
  `Trace.TraceError` con el detalle + `Error: Se ha producido un error durante la importación. {mensaje}` con el mensaje
  en una línea (espacios/saltos colapsados) y como mucho 200 caracteres (+ «…»): `ImportService.MensajeErrorInesperado`,
  usado también por el maestro (que además traza). Prueba `RowData_ErrorInesperadoDuranteLaInsercion_MensajeComunYTodoIntacto`
  (fallo simulado con el gancho `TrasLote`, mensaje multilínea de más de 300 caracteres).
- **M2a** `RowDataCsv`: lector propio `LectorLineas` (bloques de 64 K, CRLF/LF/CR como `ReadLine`, CRLF partido entre
  lecturas) con tope de **65.536** caracteres: de una línea más larga no guarda nada, error
  `Línea {n}: es demasiado larga (más de 65.536 caracteres).` (también la cabecera; la pasada 2 lanza
  InvalidDataException). Pruebas: fichero de 200.000 caracteres sin saltos -> «Línea 1: ...»; línea larga entre otras
  (sigue validando); 65.536 exactos no es «larga» y 65.537 sí; `LectorLineas_IgualQueReadLine_ConCrLfPartidosEntreLecturas`
  (12 textos × trozos de 1, 2, 3 y 1000 caracteres, comparado con `StringReader.ReadLine`). `LectorLineas` es `internal`.
- **M2b** `ArticuloController.Importar`: `ContentLength > 50 MB` -> «El archivo supera el tamaño máximo permitido
  (50 MB).» antes de leer el fichero (`maxRequestLength` de Web.config es 1 GB, así que la comprobación sí se alcanza).
  Prueba con un fichero falso cuyo `InputStream` lanza si se lee.
- **M3** Temporales del CSV en `~/App_Data/Importaciones` (`ArchivosImportacion.CarpetaVirtual`; `PrepararCarpeta` la
  crea). `Global.asax.cs` limpia huérfanos ahí y, una vez, también en `~/Content/Files` (los de versiones anteriores).
  `ProyectoOcupado` y el borrado en `finally` no cambian. Prueba de controlador: pide `~/App_Data/Importaciones` y crea la carpeta.
- **M4** Quitado `<Content Include="Content\Files\FormatFile.xml" />` de `DPI.csproj` (el fichero sigue en disco);
  quitado el TODO de ImportProgress; comentario «Sin uso desde 2026-12-23...» sobre `sp_ImportarRowDataDesdeCSV` en
  `2026-12-18_proyectos_sp.sql` (código intacto); `DPI.Tests\app.config`: la cadena ADO `DPI` vuelve al login `dpi`
  (como Web.config) con el comentario corregido. **La suite completa pasa con el login dpi** (no hace falta ningún permiso
  nuevo). Nota: la línea editada tenía un CR suelto (el fichero era LF con 1 CR); ahora es LF puro.
- **M6** `RowDataCsv.Analizar`: pedido y codProd con `Trim()` antes de comprobar vacío y longitud. Pruebas actualizadas
  (` A1 ` -> `A1`; con comillas; 50 caracteres más espacios); la prueba de BD pasa a
  `RowData_CruceConElMaestro_MayusculasSiCerosYEspaciosRecortados` (` A1` y ` 104 ` ahora cruzan).
- **M7** `RowData\Datos.cshtml`: «Cancelado» limpia `importId` y vuelve a mostrar la selección. Total de líneas con
  la misma función en las dos pantallas (y en el aviso de descartes): `formatearEntero` en `Scripts\DPI\DPI-project.js`
  (`toLocaleString('de-DE')`: en el navegador `es-ES` no separa los números de 4 cifras y así coincide con el `N0` del
  servidor).
- **M8** `CorreccionesMenoresTests`: `Articulo_Index_TotalYAvisosComoTexto` (`.text(formatearEntero(`, sin `.val(`,
  avisos con `.text(aviso)`) y `RowData_Datos_MensajesComoTextoCanceladoYTotal` (error de inicio con `.text(`, rama
  Cancelado sin `setTimeout` y con limpieza, total con `formatearEntero`).
- **M11** `RowDataController.IniciarImportacion` -> `private` (solo la usa `Importar`).
- Manual (`Views\Ayuda`): Importacion (50 MB; 65.536 en reglas y errores; espacios recortados en pedido/código y en el
  cruce; qué se borra al importar el RowData, incluidas ventas/pedidos/ubicaciones; «Importación cancelada.»;
  «Se ha producido un error durante la importación.» también en RowData), Mensajes (50 MB, línea larga, error inesperado
  y cancelada en RowData; sin «espacios al principio»), RowData (qué se borra; cancelada). Resultados, Actualizar y
  Variables («Se borran al volver a importar el maestro o el RowData») siguen siendo ciertos. Sin rutas, SQL ni App_Data.

## TDD
Esta ronda la hice cambiando el código a la vez que escribía las pruebas, así que no tengo salida RED propia (solo un
error de compilación por un `[TestMethod]` duplicado, que corregí). Las pruebas fallarían con el código anterior: ventas
sin reiniciar, mensaje de SQL sin envolver, sin tope de línea ni de tamaño, carpeta `Content/Files`, espacios conservados.

## Verificación
- `rm -rf DPI.Tests\bin` + `MSBuild DPI.Tests.csproj -t:Rebuild` y `MSBuild DPI.sln`: 0 errores, sin avisos en los ficheros tocados.
- `vstest DPI.Tests.dll` (con el login dpi): **Pruebas totales: 228, Correcto: 228** (1,2 min). Cancelación ×3: 2/2 cada vez.
- `aspnet_compiler -v /temp -p <copia de DPI con Views\Ayuda>` -> exit 0; control con error inyectado en
  `Ayuda\Importacion.cshtml` y en `RowData\Datos.cshtml` -> CS0029 en cada una. Copia `sitio4` borrada.
- IIS Express propia (`/path:D:\DESARROLLO\DPI\DPI /port:53987`): las 13 URLs (`/Help/`, Index, Proyectos, Importacion,
  Maestro, RowData, Actualizar, DatosCalculados, Parametros, Algoritmo, Resultados, Mensajes, Variables) -> 200 con su
  `<h2>`; Importacion contiene «65.536» y «50 MB». Instancia detenida (solo la del puerto 53987). Global.asax añade
  líneas a `App_Data\ConsoleLog.txt` al arrancar (fichero ya existente).
- `sqlcmd ... -b -i SQL\2026-12-23_ajustes_importacion.sql` -> exit 0; `is_not_trusted=1` -> 0 filas. BD: solo el 1061;
  0 filas de otros proyectos en Articulo, RowData, Pedido y CalcIncidenciaConjunta. `App_Data\Importaciones` no existe
  (la crean las importaciones reales); sin temporales en `Content\Files` ni `C:\Users\Public\dpi_test_*`.
- Finales de línea conservados (comprobado con PowerShell): CRLF+BOM en vistas de Articulo/RowData/Warehouse,
  `RowDataController`, `ArticuloController`, `ImportService`, `Global.asax.cs`; LF+BOM en Ayuda, `DPI-project.js`, clases
  de importación y pruebas; LF sin BOM en LEEME y SQL (como estaban).

## Archivos (esta ronda)
`SQL\LEEME_despliegue_proyectos.md`, `SQL\2026-12-22_permiso_carga_masiva.sql`, `SQL\2026-12-18_proyectos_sp.sql`,
`DPI\DPI.csproj`, `DPI\Global.asax.cs`, `DPI\Scripts\DPI\DPI-project.js`, `DPI\Models\Clases\{RowDataCsv,clsIS_Rowdata,
clsIS_Articulo,ImportService,ArchivosImportacion}.cs`, `DPI\Controllers\{RowDataController,ArticuloController}.cs`,
`DPI\Views\{RowData\Datos,Articulo\Index,Warehouse\Actualizar}.cshtml`, `DPI\Views\Ayuda\{Importacion,Mensajes,RowData}.cshtml`,
`DPI.Tests\{app.config,RowDataCsvTests,ImportacionEstructuraTests,CorreccionesMenoresTests,ProcesosTests}.cs`.
