# Informe: juego de ficheros de prueba de las importaciones (DatosPrueba)

Status: DONE

## Qué se hizo

1. `D:\DESARROLLO\DPI\DatosPrueba\Generar-DatosPrueba.ps1` (PowerShell 5.1, UTF-8 con BOM, sin dependencias externas):
   - .xlsx escritos a mano: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
     `xl/styles.xml` (mínimo: General + Texto), `xl/worksheets/sheetN.xml` (texto `t="inlineStr"`, números como `<v>`
     invariantes), varias hojas, empaquetado con `System.IO.Compression.ZipArchive`. Fecha fija en las entradas del zip,
     así que la salida es **idéntica byte a byte** en cada ejecución (comprobado con MD5 de los 31 ficheros: 0 diferencias).
   - .csv con `StreamWriter` (buffer 1 MB) + `StringBuilder` volcado cada ~1 MB; muestreo con tablas precalculadas
     (familias Zipf 0,8; artículos dentro de la familia Zipf 1,2; líneas por pedido 1-12 con media ~8,2; cantidades
     sesgadas 1-200; ~1 % negativas; ~1 % códigos `XXX`). `System.Random` con semilla => determinista.
   - Parámetros `-Salida`, `-FilasRowData` (1000000), `-Articulos` (800), `-Semilla` (20261223). Muestra un resumen.
   - **Tiempo de generación: 12,6-15,7 s en total; RowData_01 (1.000.000 líneas, 31,9 MB) ~11 s.**
2. 31 ficheros generados en `D:\DESARROLLO\DPI\DatosPrueba\` (lista y tamaños en LEEME.md y abajo).
3. `D:\DESARROLLO\DPI\DatosPrueba\LEEME.md`: uso, orden recomendado, tablas con fichero / qué prueba / mensaje exacto /
   efecto, tamaños, líneas, pedidos, artículos, descartes (9.944) y avisos del Maestro_02 (30 redondeados, 16 pesos 0).
4. `D:\DESARROLLO\DPI\DPI.Tests\DatosPruebaTests.cs` (registrado en `DPI.Tests.csproj`, categoría `DatosPrueba`,
   15 pruebas). Usa `MaestroExcel.LeerExcel` (es público) + `MaestroExcel.Validar` y `RowDataCsv.Validar`/`Filas`;
   localiza `DatosPrueba` subiendo desde `AppDomain.CurrentDomain.BaseDirectory`; `Assert.Inconclusive` si falta la
   carpeta o un fichero. Comprueba recuentos, avisos, mensajes completos de los ERR (con líneas/filas reales),
   coherencia RowData↔Maestro_01 (solo los `XXX` no cruzan; 9.944 en RowData_01), presencia de los 10 especiales,
   detección de codificaciones, y que ClosedXML abre el Maestro_01 (801 filas usadas, `0042` como texto).
5. Excel real (COM, solo lectura, `DisplayAlerts=false`): se abrieron los 13 .xlsx de maestro (todos menos ERR_08, que
   no es un libro) sin error, con el nombre original (sin «[Reparado]») y las filas/columnas esperadas
   (p. ej. `Articulos:801x3`, `Almacen Norte:401x3 Almacen Sur:401x3 Notas vacía:1x1`, `Articulos:12001x3`).
   Excel se cerró después (0 procesos EXCEL al terminar; no había ninguno antes). Script temporal en el scratchpad.

## Comandos y salida

- Generación: `powershell -NoProfile -ExecutionPolicy Bypass -File D:\DESARROLLO\DPI\DatosPrueba\Generar-DatosPrueba.ps1`
  → `RowData_01: 1.000.000 líneas, 122.591 pedidos, 9.944 líneas con código XXX` · `Maestro_02: 30 pesos redondeados, 16 pesos 0.` · `Tiempo total: 12,6 s`
- Compilación: `MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m` → `DPI -> ...\DPI.dll`, `DPI.Tests -> ...\DPI.Tests.dll`, sin errores.
- `vstest ... /TestCaseFilter:"TestCategory=DatosPrueba"` → 15/15 correctas (15 s; RowData_01 9 s).
- `vstest DPI.Tests.dll` (suite completa) → **Pruebas totales: 243, Correcto: 243** (228 previas + 15 nuevas), 1,27 min.
- BD: no se escribió nada. Solo una consulta de lectura de metadatos (`sys.columns`) para conocer la collation:
  `Articulo.codigo/descripcion`, `RowData.codProd/pedido`, `Pedido.codigo` = `varchar(50|100) Modern_Spanish_CI_AS`
  (sin mayúsculas, con tildes): base de lo que se documenta como descarte/cruce.

## Ficheros (bytes)

Maestro_01 22.214 · Maestro_02 22.221 · Maestro_03 43.341 · Maestro_04 23.546 · Maestro_05 373.780 · Maestro_06 6.346 ·
Maestro_ERR_01 2.805 · ERR_02 2.324 · ERR_03 2.371 · ERR_04 2.346 · ERR_05 2.149 · ERR_06 2.351 · ERR_07 2.424 · ERR_08 108 ·
RowData_01 31.894.330 · RowData_02 63.848 · RowData_03 637.658 · RowData_04 10.167 · RowData_05 6.740 · RowData_06 7.040 ·
RowData_07 13.482 · RowData_ERR_01 335 · ERR_02 263 · ERR_03 193 · ERR_04 293 · ERR_05 0 · ERR_06 39 · ERR_07 638.427 ·
ERR_08 939 · ERR_09 70.122 · ERR_10 162.

## Archivos tocados

- Nuevos: `DatosPrueba\Generar-DatosPrueba.ps1`, `DatosPrueba\LEEME.md`, los 31 ficheros de datos, `DPI.Tests\DatosPruebaTests.cs`, este informe.
- Modificado: `DPI.Tests\DPI.Tests.csproj` (una línea `<Compile Include="DatosPruebaTests.cs" />`).
- Producción (`DPI\`) y BD: sin cambios.

## Hallazgos

- Ningún defecto de la aplicación: todos los ficheros dan con los validadores reales exactamente el resultado y el
  mensaje previstos a partir del código y de la ayuda.
- Incidencia propia (corregida): en la primera ejecución `$PSScriptRoot` llegó vacío al valor por defecto de `-Salida`
  en Windows PowerShell 5.1 y los ficheros se generaron en `D:\DESARROLLO\DPI\` (raíz). Se borraron (solo los recién
  creados, por nombre y hora) y el script usa ahora `$MyInvocation.MyCommand.Path` si `-Salida` llega vacío.
- No verificado en navegador (fuera del alcance, sin tocar la BD): el flujo web completo. En particular, para
  `RowData_ERR_05_vacio.csv` (0 bytes) el mensaje documentado sale del validador (`RowDataController` no mira
  `ContentLength`; el model binder de MVC solo devuelve null si además no hay nombre de fichero). En el **maestro**, un
  fichero de 0 bytes daría «No se seleccionó ningún archivo.» (ArticuloController comprueba `ContentLength > 0`); no
  hay maestro de 0 bytes en el juego.
- Observación: las cifras de LEEME y de las pruebas corresponden a los parámetros por defecto; con otros parámetros las
  pruebas de recuento fallarán (documentado en LEEME y en el comentario de la prueba).

## Autorrevisión

Completitud: todos los ficheros pedidos con sus nombres; LEEME con orden de uso, tabla de mensajes exactos y cifras;
prueba automática y comprobación ClosedXML + Excel COM. Calidad: generador determinista byte a byte y rápido; mensajes de
la prueba copiados del código (MaestroExcel/RowDataCsv). YAGNI: sin cambios en producción. Pruebas: salida limpia.
