# Tarea B: importador de RowData en C# (todo o nada)

Status: DONE_WITH_CONCERNS (ver "Preocupaciones")

## Qué se hizo

### 1. `DPI\Models\Clases\RowDataCsv.cs` (nuevo, puro, sin BD; registrado en DPI.csproj)
- `RowDataCsv.DetectarCodificacion(Stream)`: BOM UTF-8 / UTF-16 LE / UTF-16 BE respetado; sin BOM, recorre el flujo con
  un decodificador UTF-8 ESTRICTO (por bloques de 64 KB, también detecta una secuencia cortada al final) y, si no es
  UTF-8 válido, Windows-1252.
- `RowDataCsv.Validar(Stream, CancellationToken, Action<int> progreso = null)` -> `ValidacionRowData`
  (`FilasValidas`, `Errores` (máx. 10, con línea FÍSICA; la cabecera es la 1), `TotalErrores`, `Correcta`,
  `MensajeError` sin el prefijo "Error: "). Streaming con `StreamReader.ReadLine` (acepta CRLF, LF y CR solo),
  cancelable cada 1024 líneas, progreso 0-100 por posición del flujo.
- `RowDataCsv.Filas(Stream)` -> `IEnumerable<FilaRowData>` (Linea, Fecha, Pedido, CodProd, Cantidad), streaming; si
  encuentra una fila no válida (fichero cambiado entre pasadas) lanza `InvalidDataException`.
- Reglas: primera línea = cabecera (contenido ignorado); líneas vacías o de solo `;`/espacios ignoradas (pero cuentan
  para el número de línea); `;` con comillas dobles al inicio de campo (`;` dentro y `""` escapada; una comilla en medio
  de un campo sin comillas es un carácter más; una comilla sin cerrar llega hasta el final de la línea); 4 campos;
  fecha `d/m/aaaa` o `dd/mm/aaaa` (recortando espacios), fecha real y año >= 1753 (rango de `datetime`);
  pedido y codProd no vacíos tras recortar y <= 50 caracteres (se guardan SIN recortar, como antes: " A1" sigue sin
  cruzar con "A1"); cantidad `^[+-]?\d+$` dentro de `int` (recortando espacios). Un error por línea (el primero).
- Mensajes exactamente los del brief; el valor mostrado se acota a 40 caracteres + "…". Mensaje completo:
  `El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: ...; Línea 9: ... (y N más).`
  y `El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).`

### 2. `IS_RowData` (`clsIS_Rowdata.cs`, reescrito)
- `StartImport(string rutaArchivo)` (sin FormatFile.xml). Misma infraestructura (BackgroundProcessBase, GestorProcesos,
  `ArchivosImportacion.Usar` borra el fichero siempre; si no arranca, se borra en el finally).
- Pasada 1: `RowDataCsv.Validar` sobre un `FileStream` (SequentialScan), progreso 0-40 %
  ("En progreso (validando el archivo): N% completado"). Si no es correcta -> `InvalidDataException(MensajeError)` ->
  estado `Error: ...` sin tocar la BD.
- Pasada 2: UNA transacción: `BorrarCalculados` (ImportService) + `DELETE FROM dbo.RowData WHERE idProyecto` +
  `SqlBulkCopy` (Default, sin TableLock, BatchSize 5000, timeout 0, columnas fecha/pedido/codProd/cantidad/idProyecto
  mapeadas por nombre) alimentado por lotes `DataTable` de 5000 filas de `RowDataCsv.Filas` (memoria acotada);
  progreso 40-99 % ("En progreso (importando): ..."), cancelación comprobada antes de cada lote y antes del Commit;
  comprobación `insertadas == FilasValidas`. Cualquier excepción -> Rollback; si el token está cancelado se relanza
  `OperationCanceledException` (estado `Cancelado`). `TotalLineas` = filas insertadas.
- Ya no se usan `sp_ImportarRowDataDesdeCSV`, `ImportProgress` ni `FormatFile.xml` (no se han borrado).

### 3. `RowDataController` y `Views\RowData\Datos.cshtml`
- `Importar` delega en `IniciarImportacion`, que comprueba `Path.GetExtension(...) == ".csv"` con
  `OrdinalIgnoreCase` ("Formato de archivo no soportado." si no) ANTES de tocar nada; ya no usa
  `Server.MapPath("~/Content/Files/FormatFile.xml")`; el borrado del temporal en finally se conserva.
- Vista: si el servidor no devuelve `importId`, `mostrarErrorInicio(data.message)` lo muestra en el panel de estado con
  `.text()` (no HTML) como `Error: <mensaje>` y vuelve a mostrar el panel de selección; sin mensaje (o error AJAX) el
  genérico «Error al iniciar la importación.». Desaparecen los `alert(...)` (incluido el «...XXX»). El sondeo de
  `GetImportStatus` no cambia (para en Completado / Cancelado / `Error...`).

### 4. Pruebas
- `DPI.Tests\RowDataCsvTests.cs` (nuevo, 14 pruebas sin BD, registrado en DPI.Tests.csproj): CRLF/LF/CR con y sin
  salto final; líneas en blanco intermedias/finales, `;;;`, ` ; ;\t;` (y número de línea de errores tras líneas
  ignoradas); cabecera siempre descartada; comillas (`;` dentro, `""`); BOM UTF-8, UTF-8 sin BOM, Windows-1252, UTF-16
  LE/BE con BOM (con CAFÉ/PEÑA) y detección; secuencia UTF-8 cortada -> 1252; fechas (`1/1/2023`, 29/02/2024 válidas;
  `2023-01-01`, `01/01/23`, `31/02/2023`, `01/13/2023`, `29/02/2023`, `00/01/2023`, `01-01-2023`, `01.01.2023`,
  `01/01/2023 10:30`, `01/01/0001`, vacía -> error con línea); 3, 5 (`;` final) y 1 columna; cantidad `-4`, ` 3 `,
  `+5`, int.MaxValue válidas y `1,5`, `1.5`, `abc`, `1.000`, `2147483648`, `1e3`, `- 4`, vacía -> error; pedido/código
  vacío, solo espacios, `""`, 51 caracteres -> error y 50 válido; vacío / solo cabecera / solo BOM / cabecera + líneas
  vacías -> "sin líneas de datos"; >10 errores -> 10 + "(y 2 más)"; <=10 sin resto; progreso monótono hasta 100 y
  cancelación.
- `ImportacionEstructuraTests.cs` (RowData reescrito; maestro sin tocar): `AyudaImport` sin FormatFile
  (`ImportarCsv(..., conBom)`, `EscribirCsv`, `CrearCalculados`, `Estado` = RowData + 4 tablas de calculados). Cada
  proyecto de prueba tiene maestro, RowData PREV y una fila por tabla de calculados; `ErrorYDatosIntactos` compara el
  estado completo antes/después; `RowDataCompletado` comprueba filas, TotalLineas y calculados borrados. 19 pruebas:
  CRLF; LF y CR (antes 0 filas); cabecera; negativos; pedido/código vacíos con línea; cantidad no entera; fechas;
  **`RowData_PedidoYCodigoHasta50Caracteres_YCruzanConElMaestro`** (reescribe `RowData_PedidoYCodigoHasta10Caracteres`:
  11 y 50 caracteres se importan y cruzan tras Transf/ActualizarVentas; 51 -> error con línea);
  **`RowData_ErrorEnCualquierLineaDeUnFicheroGrande_TodoONada`** (reescribe `RowData_ErrorEnUnLote_ImportacionParcial`:
  20.000 líneas con error en la 2, la 15.000 o la 20.001 -> nada cambia); más de 10 errores con "(y 5 más)";
  cancelación con `DetenerEjecucion` cuando el progreso pasa del 50 % (400.000 filas) -> `Cancelado`, CSV borrado,
  proyecto libre y estado idéntico; producto fuera del maestro; cruce mayúsculas/ceros/espacios; tildes/Ñ en ANSI,
  UTF-8, UTF-8 con BOM y UTF-16 con BOM CRUZAN; líneas en blanco/`;;;` ignoradas; comillas; columnas/separador
  distintos (UTF-16 sin BOM sigue siendo error); vacío/solo cabecera -> error y datos intactos; líneas repetidas sumadas.
  Eliminadas (fijaban defectos que ya no existen): `RowData_DEFECTO_SoloLF_CompletadoSinFilas`,
  `RowData_CodigosConTildeOEnie_NoCruzanEnNingunaCodificacion`, `RowData_LineasEnBlanco_Error`,
  `RowData_ComillasNoSeInterpretan`, `RowData_SoloCabeceraOVacio_CompletadoYRowDataVacio` (sustituidas por las nuevas).
- `ProcesosTests.cs`: sin FormatFile; `ImportarRowData_Correcto_...` (ya no mira ImportProgress; comprueba Progress 100);
  `ImportarRowData_ConError_NoTocaNada_EliminaElCsvYQuedaLibre` (mensaje con línea, RowData y calculados intactos);
  `ImportarRowData_EnCurso_ProyectoOcupado` (el bloqueo controlado ahora es una fila de RowData del proyecto sin
  confirmar; comprueba EnCurso, ProyectoOcupado y que no se puede iniciar otra); nueva
  `RowDataController_Importar_CsvSinDistinguirMayusculas_YMensajesDelServidor` (null, `.txt`, `.csv.xlsx`, sin
  extensión -> mensajes; `DATOS.CSV` se importa y el temporal se borra). Dobles añadidos: `ServidorFalso` (MapPath) y
  `ArchivoFalso` (HttpPostedFileBase).

## RED / GREEN
- RED 1: `RowDataCsvTests` con un esqueleto que lanza `NotImplementedException`: 14/14 «Con error».
- RED 2: tras reescribir las pruebas de BD con `StartImport(ruta)`: la compilación falla
  (`CS7036 ... parámetro requerido "formatoArchivo" de IS_RowData.StartImport(string, string)`, 6 llamadas).
- GREEN: `vstest /TestCaseFilter:"FullyQualifiedName~RowData|FullyQualifiedName~ProcesosTests"` -> 57/57 correctas.
- Suite completa: `MSBuild DPI.sln -v:m` sin errores (solo 3 avisos CS0168 previos en clsRowDataHandler y
  RowDataController.RenderTableRows, Tarea D); `vstest DPI.Tests.dll` -> **Pruebas totales: 161, Correcto: 161**
  (143 previas; RowData de estructura pasa de 17 a 19 pruebas, RowData de Procesos de 2 a 4, más 14 unitarias:
  143 + 2 + 2 + 14 = 161). Cancelación y "en curso" repetidas 3 veces más: verdes.

## Rendimiento con el CSV real (`DPI\Content\Files\Rowdata.csv`, 29,7 MB, 1.048.001 líneas)
Prueba temporal (copia del fichero a la carpeta de pruebas, proyecto de prueba, eliminado después; la prueba y su
entrada en el csproj se borraron):
```
Status=Completado TotalLineas=1048000 FilasBD=1048000 LineasFichero=1048001
Tiempo total=45,1 s; validacion~4,8 s
WorkingSet inicial=77 MB max=89 MB; Privada inicial=59 MB max=72 MB; GC heap inicial=2 MB max=16 MB
```
Importa el fichero completo (cantidades negativas y códigos fuera del maestro incluidos) en 45 s (validación ~5 s,
inserción ~40 s) con ~12-16 MB de memoria extra: no carga el fichero en memoria. (El `sp_EliminarProyecto` del proyecto
de 1 M filas tardó ~1 min más.)

## Vistas
`aspnet_compiler -v /temp -p <copia de DPI sin obj, _bak_accesos, Ayuda, Content\Files, *.edmx>` -> exit 0; control:
un error inyectado en la copia de `Views\RowData\Datos.cshtml` da `CS0029` (las vistas sí se compilan). Copia borrada.

## Verificaciones de entrega
- BD: solo el proyecto real 1061 (no tocado; su RowData estaba y sigue vacío); 0 filas de proyectos de prueba en
  RowData, Articulo, Pedido, calculados e ImportProgress.
- `C:\Users\Public\dpi_test_import*`: no existe; `DPI\Content\Files` sin ficheros `<id>_<guid>_*`.
- Finales de línea/BOM: todos los ficheros tocados LF y UTF-8 con BOM (los dos nuevos también).

## Archivos
- Nuevos: `DPI\Models\Clases\RowDataCsv.cs`, `DPI.Tests\RowDataCsvTests.cs`.
- Modificados: `DPI\Models\Clases\clsIS_Rowdata.cs`, `DPI\Controllers\RowDataController.cs`,
  `DPI\Views\RowData\Datos.cshtml`, `DPI.Tests\ImportacionEstructuraTests.cs`, `DPI.Tests\ProcesosTests.cs`,
  `DPI\DPI.csproj`, `DPI.Tests\DPI.Tests.csproj`.

## Autorrevisión
- Completitud: objetivos 1-6 del brief cubiertos; SP, ImportProgress y FormatFile.xml quedan sin uso y sin borrar.
- Disciplina: sin cambios en maestro (Tarea C) ni en RenderTableRows (Tarea D).
- Cambios de comportamiento a reflejar en el manual (Tarea E): las fechas `01-01-2023`, `01.01.2023` y
  `01/01/2023 10:30` que antes aceptaba SQL Server ahora son error (la spec fija `dd/mm/aaaa`); `"A1"` entre comillas
  ahora se lee `A1`; una línea con `;` final (5 columnas) es error; el estado de progreso dice
  "En progreso (validando el archivo|importando): N% completado".

## Preocupaciones
1. Inserción sin TableLock en una transacción: con lotes de 5000 filas (más el índice `IX_RowData_idProyecto`)
   SQL Server probablemente escale a bloqueo de tabla en `RowData` (y el `DELETE` del RowData previo de un proyecto
   grande también), así que durante una importación grande (~45 s por 1 M filas) las lecturas de RowData de OTROS
   proyectos pueden esperar hasta el commit. Era similar con el SP antiguo (borrado + inserción); no se ha cambiado
   `LOCK_ESCALATION` (decisión de arquitectura, fuera de alcance).
2. El rendimiento (~26.000 filas/s) es el de una inserción con registro completo y sin TableLock; aceptable para el
   volumen real, pero no rápido.
3. `UTF-16` sin BOM no se reconoce (se lee como UTF-8 y da errores de columnas/fecha con línea): igual que lo pedido
   (solo BOM UTF-16).

## Fix round 1

### Nota sobre finales de línea (corrige el informe anterior)
La comprobación `grep -c -P '\r$'` de Git Bash en esta máquina devuelve 0 también en ficheros CRLF (no ve el `\r`),
así que el informe anterior se equivocaba. Recontado con `tr -cd '\r' | wc -c` y comparado con la instantánea
`D:\Copia_Seguridad\DPI_snap\11`:
- **CRLF + BOM** (como estaban): `DPI\Controllers\RowDataController.cs` y `DPI\Views\RowData\Datos.cshtml`. Se editaron
  con Edit, que conserva el CRLF (286/286 y 235/235 CR/LF).
- **LF + BOM** (como estaban en la instantánea): `clsIS_Rowdata.cs`, `ImportacionEstructuraTests.cs`,
  `ProcesosTests.cs`, `DPI.csproj` y `DPI.Tests.csproj`. Los nuevos `RowDataCsv.cs` y `RowDataCsvTests.cs` también son LF + BOM.
- Los ficheros SQL y el LEEME están en UTF-8 sin BOM con LF, como antes.

### Cambios
1. **IMPORTANT 1, dígitos Unicode** (`RowDataCsv.cs`): `PatronFecha` y `PatronEntero` usan `[0-9]` en lugar de `\d`.
   Día, mes y año se leen con `int.Parse(..., NumberStyles.None, InvariantCulture)` y la cantidad con
   `int.TryParse(..., NumberStyles.AllowLeadingSign, InvariantCulture)` tras el patrón. Así una fecha `１/1/2023` o
   una cantidad `١٢` da error con su línea y su causa, nunca una FormatException.
   Regla de la cantidad: entero de `int` (-2147483648..2147483647) con signo opcional `+` o `-` pegado y solo dígitos
   ASCII, después de recortar los espacios de alrededor. `+5` y ` 5 ` son válidos. `- 4`, `1,5`, `1.5`, `1.000`,
   `1e3`, `-2147483649`, `2147483648` y la cantidad vacía son error.
2. **IMPORTANT 2, FK no confiable**:
   - `clsIS_Rowdata.cs` usa `SqlBulkCopyOptions.CheckConstraints`.
   - `SQL\2026-12-23_ajustes_importacion.sql` tiene un paso nuevo, dentro de la misma transacción e idempotente.
     Ejecuta `ALTER TABLE dbo.<t> WITH CHECK CHECK CONSTRAINT <fk>` solo para las FK de `dbo` hacia `Proyecto` o
     `Articulo` con `is_not_trusted = 1` y que no estén deshabilitadas. Después comprueba que no queda ninguna así;
     si queda alguna, lanza `THROW 50002`.
   - Ejecuciones con `-b`:
     - La 1.ª validó `FK_Articulo_Proyecto` y `FK_RowData_Proyecto` (exit 0).
     - La 2.ª no tuvo nada que hacer (exit 0).
     - Después las 10 FK tienen `is_not_trusted = 0`.
   - Prueba nueva `RowData_ImportacionCorrecta_FkRowDataProyectoSigueDeConfianza`.
   - Nota para la Tarea C: las pruebas del maestro (`clsIS_Articulo.cs`, que no se ha tocado) vuelven a dejar
     `FK_Articulo_Proyecto` con `is_not_trusted = 1`. Tras la suite completa se volvió a ejecutar el script y quedan
     0 FK no confiables.
3. **IMPORTANT 3, bloqueos**: el código no cambia. He añadido la sección «10. Importaciones grandes y bloqueos» a
   `SQL\LEEME_despliegue_proyectos.md`. No se ha ejecutado nada en la BD.
   - Contenido de la sección: la importación es una sola transacción; puede escalar a bloqueo de toda la tabla
     RowData (umbral de unos 5.000 bloqueos por instrucción, con lotes de 5.000 filas más el índice, y un DELETE
     grande); hay riesgo de timeout (30 s por defecto) para otros proyectos; y recomienda
     `ALTER DATABASE DPI SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE` en una ventana de mantenimiento,
     con el coste de tempdb.
   - Medición: 45 s por millón de filas (validación ~5 s, inserción ~40 s).
   - La escalada no se midió con una sesión concurrente. Es un razonamiento sobre el umbral documentado de SQL
     Server, no una observación.
4. **MINOR a**: se toleran columnas sobrantes al final si están vacías o en blanco (`;`, `;;`, `; ;`, `""`). Si
   alguna tiene contenido, sigue el error «se esperaban 4 columnas ... y hay k» (por ejemplo `3;;x` da 6).
   Las pruebas de BD se ajustaron: `3;` y `4;;` se importan, `3;;x` es error.
5. **MINOR b**: pruebas unitarias nuevas.
   - `Validar_CanceladoAMitadDeLaPasada`: un `MemoryStream` cancela el token tras leer la detección más la mitad de
     la pasada de validación. Se comprueba que salta OperationCanceledException y que se lee menos de 2 × la longitud.
   - `Utf8InvalidoAMitad_TodoWindows1252_ValidarYFilasCoherentes`: un byte 0xE9 entre 6.000 filas hace que todo se
     lea como 1252. `Validar` da 6.001 filas, `Filas` da las mismas 6.001, y la fila 3.002 tiene el código `CAFé`.
   - `ComillaSinCerrar_LlegaAlFinalDeLaLinea`: `01/01/2023;"100;A1;3` da «y hay 2».
   - `SaltoDeLineaDentroDeComillas_SeParteEnLineasFisicas`: documenta el resultado real. No hay campos multilínea;
     la fila se parte en las líneas 2 y 3, que dan errores de 2 y 3 columnas.
   - También `ColumnasSobrantesVaciasAlFinal_SeToleran`, `DigitosNoAscii_ErrorConLinea` y `Cantidad_LimitesDeInt`.
6. **MINOR c**: antes de convertir una excepción en cancelación se registra la original con
   `Trace.TraceError("Importación de RowData del proyecto {0} cancelada; excepción original: {1}", ...)`.
7. **MINOR d**: `ImportarRowData_EnCurso_ProyectoOcupado` hace el segundo intento con otro fichero (`otro.csv`) y
   comprueba de forma determinista que:
   - el intento devuelve null;
   - `otro.csv` se ha borrado;
   - el CSV de la importación en curso sigue existiendo.

### RED / GREEN
- RED (unitarias): `vstest /Tests:RowDataCsvTests` da 21 pruebas, 19 correctas y 2 incorrectas.
  - `ColumnasSobrantesVaciasAlFinal_SeToleran`: «y hay 5/6».
  - `DigitosNoAscii_ErrorConLinea`: excepción, que es el defecto.
  - `Cantidad_LimitesDeInt` y las de casos límite pasaron ya: fijan comportamiento que era correcto.
- RED (FK): volviendo temporalmente a `SqlBulkCopyOptions.Default`, `RowData_ImportacionCorrecta_FkRowDataProyectoSigueDeConfianza`
  falla con «Se esperaba <False>, pero es <True>. is_not_trusted debe seguir a 0 tras la importacion». Después se
  restauró el fichero byte a byte y se reejecutó el script.
- GREEN:
  - `MSBuild DPI.sln -v:m`: sin errores.
  - `vstest DPI.Tests.dll`: **Pruebas totales: 169, Correcto: 169** (161 + 7 unitarias nuevas + 1 de BD).
- Entrega:
  - BD: solo el proyecto 1061 y 0 filas en RowData, Articulo, Pedido, calculados e ImportProgress.
  - 0 FK no confiables, tras reejecutar el script.
  - No existe `C:\Users\Public\dpi_test_import*` y no hay temporales `<id>_<guid>_*` en `Content\Files`.

### Archivos de esta ronda
- `DPI\Models\Clases\RowDataCsv.cs`
- `DPI\Models\Clases\clsIS_Rowdata.cs`
- `DPI.Tests\RowDataCsvTests.cs`
- `DPI.Tests\ImportacionEstructuraTests.cs`
- `DPI.Tests\ProcesosTests.cs`
- `SQL\2026-12-23_ajustes_importacion.sql`
- `SQL\LEEME_despliegue_proyectos.md`
