# Verificación empírica de las importaciones (Maestro Excel y RowData CSV)

Fecha: 2026-12-22. Verificado con ficheros reales generados por las pruebas (`.xlsx` con ClosedXML; `.csv` escritos byte a byte) e importados **por el mismo camino que la aplicación**:

- Maestro: `IS_Articulo.Para(id).StartImport(bytes)` (ExcelDataReader con `UseHeaderRow = true` + `SqlBulkCopy` en una transacción).
- RowData: `IS_RowData.Para(id).StartImport(ruta, FormatFile.xml)` → `sp_ImportarRowDataDesdeCSV` (conteo con `OPENROWSET`+FormatFile, carga con `BULK INSERT` por lotes de 10.000, `CONVERT(date, fecha, 103)`).
- Cruce con el maestro: `TransfRowDataToPedidos` (vista `vPedidos`, `INNER JOIN` por `idProyecto` y `codigo = codProd`, `GROUP BY codigo, fecha, idArticulo` con `SUM`) + `sp_ActualizarVentasYPedidos`.

Pruebas que fijan estos resultados: `DPI.Tests\ImportacionEstructuraTests.cs` (33 pruebas, categoría `BD`). Cada caso crea un proyecto `__ayuda__` con un estado previo (maestro con el artículo `PREV1`; RowData con una línea `PREV`) para comprobar si la importación es todo-o-nada, y lo elimina con `sp_EliminarProyecto`.

**Qué ve el usuario.** Maestro: si hay error, un `alert` con el texto del estado (`ArticuloController.GetImportStatus` → `message = Status`); si va bien, el total de artículos (`TotalLineas`). RowData: el texto del estado en `#statusMessage`; si va bien, el número de líneas (`TotalLineas`) en `#lineasCount`. En la tabla, «Mensaje exacto» es ese texto literal (los saltos de línea se muestran como ⏎).

Hechos ya conocidos (no repetidos): cabeceras `CodProd`/`Descripcion`/`Peso` en la fila 1, todas las hojas, longitudes 50/100, `peso int`, mensaje de duplicados; CSV de 4 columnas por orden con `;`, primera línea ignorada, fecha dd/mm/aaaa, `pedido` y `codProd` varchar(10).

## Maestro (Excel)

Estado previo en cada caso: maestro con `PREV1`. «Intacto» = tras el error el maestro sigue siendo exactamente `PREV1` (y los calculados no se tocan: toda la importación va en una transacción).

| Caso | Entrada | Resultado observado | Mensaje exacto que ve el usuario | Todo-o-nada |
|---|---|---|---|---|
| M1 | 3 columnas `CodProd, Descripcion, Peso`, 3 filas | 3 artículos; sustituye a `PREV1` | (éxito) total 3 | Sí |
| M2 | 7 columnas, extra y en otro orden (`Familia, Peso, Otra, Descripcion, X, CodProd, Y`); también `Descripcion, CodProd, Peso` | Se importan bien: las columnas se buscan **por nombre**; las demás se ignoran | (éxito) | Sí |
| M3 | Falta la columna `Peso` | Nada importado | `Error: La ColumnName 'Peso' no coincide con ninguna columna del origen de datos.` | Sí, intacto |
| M4a | Cabecera `Descripción` (con tilde) | Nada importado | `Error: La ColumnName 'Descripcion' no coincide con ninguna columna del origen de datos.` | Sí, intacto |
| M4b | `codprod` (minúsculas) o `CODPROD/DESCRIPCION/PESO` | Se importa bien: **no distingue mayúsculas** en la cabecera | (éxito) | Sí |
| M4d | `Peso ` (espacio final en la cabecera) | Nada importado | `Error: La ColumnName 'Peso' no coincide con ninguna columna del origen de datos.` | Sí, intacto |
| M4e | Fila 1 con un título y la cabecera en la fila 2 | Nada importado | `Error: La ColumnName 'CodProd' no coincide con ninguna columna del origen de datos.` | Sí, intacto |
| M5 | Peso numérico decimal 0,33 / 2,5 / 524,6 / 0,5 / 1,5 / 3,5 / 2,7 | Se **redondea al entero, y los ,5 al par** (redondeo bancario): 0 / 2 / 525 / 0 / 2 / 4 / 3 | (éxito) | Sí |
| M5b | Peso como **texto** `"2,5"` o `"2.5"` | Nada importado | `Error: El valor del tipo especificado String del origen de datos no se puede convertir al tipo int de la columna de destino especificada.` | Sí, intacto |
| M6a | Peso vacío | Nada importado | `Error: La columna 'peso' no admite DBNull.Value.` | Sí, intacto |
| M6b | Peso negativo `-3` | Se guarda `-3` (sin validación) | (éxito) | Sí |
| M6c | Peso `abc` | Nada importado | `Error: El valor del tipo especificado String del origen de datos no se puede convertir al tipo int de la columna de destino especificada.` | Sí, intacto |
| M6d | Peso como texto `"5"` | Se guarda 5 | (éxito) | Sí |
| M6e | Peso 3.000.000.000 (> int) | Nada importado | `Error: El valor del tipo especificado Double del origen de datos no se puede convertir al tipo int de la columna de destino especificada.` | Sí, intacto |
| M7a | Fila completamente vacía en medio | Nada importado (la fila vacía cuenta como artículo sin código) | `Error: La columna 'codigo' no admite DBNull.Value.` | Sí, intacto |
| M7b | Filas vacías al final (con formato/color, o con celdas de texto vacío) | Se ignoran; se importa bien | (éxito) | Sí |
| M8 | Código numérico `2`; texto `"0002"`; número 12345678901; número 2,5; número 1E+20 | Se guardan `2`, `0002` (el texto conserva los ceros), `12345678901`, `2,5` (con la coma de la cultura del servidor), `1E+20` | (éxito) | Sí |
| M9a | `A1` y `a1` | Duplicado (la BD no distingue mayúsculas) | `Error: El maestro contiene códigos de artículo duplicados: A1. No se ha importado nada; el maestro anterior se mantiene.` | Sí, intacto |
| M9b | `B1` y `B1 ` (espacio final) | Duplicado | `Error: El maestro contiene códigos de artículo duplicados: B1. No se ha importado nada; el maestro anterior se mantiene.` | Sí, intacto |
| M9c | `C1` y ` C1` (espacio inicial) | Dos artículos distintos (se guarda el espacio) | (éxito) | Sí |
| M9d | `PEÑA`/`PENA`, `CAFÉ`/`CAFE` | Cuatro artículos distintos (distingue acentos) | (éxito) | Sí |
| M10a | Dos hojas con la misma cabecera | Se importan ambas | (éxito) | Sí |
| M10b | Mismo código en las dos hojas | Duplicado | `Error: El maestro contiene códigos de artículo duplicados: A1. No se ha importado nada; el maestro anterior se mantiene.` | Sí, intacto |
| M10c | Segunda hoja de notas (otra cabecera) | Nada importado | `Error: No se puede encontrar la columna 2.` | Sí, intacto |
| M10d | Segunda hoja vacía | Se ignora; se importa la primera | (éxito) | Sí |
| M10e | Segunda hoja con `Peso, CodProd, Descripcion` | Nada importado | `Error: El valor del tipo especificado String del origen de datos no se puede convertir al tipo int de la columna de destino especificada.` | Sí, intacto |
| M10f | Segunda hoja con `Descripcion, CodProd, Peso` | **Se importa cruzada sin avisar**: código = descripción y descripción = código (ver Defectos) | (éxito) | — |
| M11 | Código de 50 / 51 caracteres; descripción de 101 | 50: bien. 51 y 101: nada importado | 51: `Error: La longitud de la columna que se recibió del cliente bcp para colid 1 no es válida.` · 101: `Error: La longitud de la columna que se recibió del cliente bcp para colid 2 no es válida.` | Sí, intacto |
| M11d | Código de 11 caracteres | Se importa (pero no podrá venir en RowData: ver Defectos) | (éxito) | Sí |
| M12 | Descripción vacía / código vacío | Nada importado | `Error: La columna 'descripcion' no admite DBNull.Value.` · `Error: La columna 'codigo' no admite DBNull.Value.` | Sí, intacto |
| M13 | Libro solo con la cabecera | **El maestro queda vacío** (0 artículos) | (éxito) total 0 | Sí, pero vacía el maestro |
| M14 | Reimportar | Sustituye el maestro entero del proyecto y borra sus calculados (Pedido, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20); RowData y Parámetros se conservan; si falla, no se toca nada (ya fijado en `ProcesosTests.ImportarMaestro_*`) | — | Sí |
| M15 | `.txt` renombrado a `.xlsx`; fichero vacío | Nada importado | `Error: Invalid file signature.` | Sí, intacto |

## RowData (CSV)

Estado previo en cada caso: maestro `A1`, `A2` y RowData con una línea `PREV`. Antes de llamar al SP la aplicación ya ha borrado (y confirmado) los calculados del proyecto; el SP borra el RowData del proyecto **antes** de leer el fichero y no usa transacción. Por eso **ninguna importación de RowData es todo-o-nada**: en todos los casos de error el RowData anterior desaparece.

| Caso | Entrada | Resultado observado | Mensaje exacto que ve el usuario | Todo-o-nada |
|---|---|---|---|---|
| R1 | Cabecera + 3 líneas, finales CRLF (Windows) | 3 filas correctas | `Completado`, 3 líneas | — |
| R1b | Igual con finales **solo LF** (Unix) | **0 filas** importadas, pero informa 3 líneas | `Completado`, 3 líneas (falso; ver Defectos) | No: RowData anterior borrado |
| R1c | Finales solo CR (Mac antiguo) | 0 filas | `Completado`, 0 líneas | No |
| R2a | Cabecera con otros nombres (`x;y;z;w`) | Se ignora la primera línea sea cual sea; 1 fila | `Completado`, 1 línea | — |
| R2b | **Sin cabecera** | **Se pierde la primera línea de datos** | `Completado`, 1 línea (de 2) | — |
| R3 | Cantidad `-3` | Se guarda -3; al procesar, Pedido -3 y ventas del artículo -3 (órdenes 1) | `Completado` | — |
| R4a | Cantidad vacía | Nada | `Error: No se puede insertar el valor NULL en la columna 'cantidad', tabla 'DPI.dbo.RowData'. La columna no admite valores NULL. Error de INSERT.⏎Se terminó la instrucción.` | No: RowData vacío |
| R4b | Cantidad `1,5` | Nada | `Error: Error de conversión al convertir el valor nvarchar '1,5' al tipo de datos int.` | No: RowData vacío |
| R4c | Cantidad `1.5` / `1.000` / `abc` | Nada | `Error: Error de conversión al convertir el valor nvarchar '1.5' al tipo de datos int.` (ídem con `'1.000'`, `'abc'`) | No: RowData vacío |
| R4d | Cantidad ` 3 ` (espacios) | Se acepta: 3 | `Completado` | — |
| R5a | Fecha `1/1/2023`, `01-01-2023`, `01.01.2023`, `01/01/2023 10:30` | Se aceptan: 2023-01-01 (la hora se descarta) | `Completado` | — |
| R5b | Fecha `2023-01-01`, `01/01/23`, `01/13/2023` (mes 13), `31/02/2023` | Nada | `Error: Error al convertir una cadena de caracteres en fecha y/u hora.` | No: RowData vacío |
| R5e | Fecha vacía | Nada | `Error: No se puede insertar el valor NULL en la columna 'fecha', tabla 'DPI.dbo.RowData'. La columna no admite valores NULL. Error de INSERT.⏎Se terminó la instrucción.` | No: RowData vacío |
| R6a | Pedido de 10 caracteres | Se acepta | `Completado` | — |
| R6b | Pedido o código de 11 a 50 caracteres | Nada (el mensaje no dice qué columna ni qué línea) | `Error: Los datos de cadena o binarios se truncarían.⏎Se terminó la instrucción.` | No: RowData vacío |
| R6c | Campo de más de 50 caracteres | Nada | `Error: Error de conversión de datos de carga masiva (tipo no coincidente o carácter no válido para la página de códigos especificada) en la fila 2, columna 3 (codProd).` | No: RowData vacío |
| R6d | 10.006 líneas, la última con código de 11 caracteres | **Importación parcial**: quedan las 10.000 del primer lote | `Error: Los datos de cadena o binarios se truncarían.⏎Se terminó la instrucción.` | No: parcial |
| R6e | 10.006 líneas, la primera con código de 11 caracteres | **Parcial**: se descarta el primer lote entero (10.000) y se importan las 6 del segundo | Mismo mensaje | No: parcial |
| R7 | Líneas con un código que no está en el maestro (`ZZ`) | RowData las guarda (3 filas); al procesar, **se descartan sin aviso** de Pedido; ventas/órdenes solo cuentan `A1` (`A2` queda 0/0) | `Completado`, 3 líneas | — |
| R8 | Maestro `A1`, `0002`; CSV `2`, `0002`, `a1`, `A1 ` (espacio final), ` A1` (espacio inicial) | Cruzan: `0002`, `a1` (no distingue mayúsculas), `A1 `. **No cruzan**: `2` (≠ `0002`), ` A1` | `Completado` | — |
| R8b | Maestro `CAFÉ`; CSV `CAFE` | No cruza (distingue acentos) | `Completado` | — |
| R9a | Una o varias líneas en blanco al final, o una línea final con espacios | Nada | `Error: Carga masiva: fin de archivo inesperado en el archivo de datos.⏎El proveedor OLE DB 'BULK' del servidor vinculado '(null)' informó de un error. El proveedor no proporcionó información acerca del error.⏎No se puede capturar una fila del proveedor OLE DB 'BULK' para el servidor vinculado '(null)'.` | No: RowData vacío |
| R9b | Última línea sin salto de línea | Se importa bien (2 de 2) | `Completado`, 2 líneas | — |
| R9c | Línea en blanco en medio | Nada | `Error: Error al convertir una cadena de caracteres en fecha y/u hora.` | No: RowData vacío |
| R9d | Línea final `;;;` (típica de Excel con celdas vacías) | Nada | `Error: No se puede insertar el valor NULL en la columna 'fecha', tabla 'DPI.dbo.RowData'. ...` (igual que R5e) | No: RowData vacío |
| R10 | BOM UTF-8 al principio, con cabecera | Sin efecto (cae en la cabecera, que se ignora) | `Completado` | — |
| R10b | BOM UTF-8 sin cabecera | Se pierde la primera línea de datos (como R2b) | `Completado` | — |
| R11a | Todos los campos entre comillas | Nada (las comillas no se quitan) | `Error: Error al convertir una cadena de caracteres en fecha y/u hora.` | No: RowData vacío |
| R11b | `;` dentro de un campo entre comillas (`"1;0"`) | Nada (el `;` separa igualmente) | `Error: Error de conversión al convertir el valor nvarchar 'A1;3' al tipo de datos int.` | No: RowData vacío |
| R11c | Solo el código entre comillas (`"A1"`) | Se guarda `"A1"` con comillas → no cruzará con el maestro | `Completado` | — |
| R12a | 5 columnas (`...;3;x`) o `;` al final de la línea | Nada | `Error: Error de conversión al convertir el valor nvarchar '3;x' al tipo de datos int.` (o `'3;'`) | No: RowData vacío |
| R12b | 3 columnas | Nada | `Error: Carga masiva: fin de archivo inesperado...` (igual que R9a) | No: RowData vacío |
| R12c | Separador `,` o tabulador | Nada | `Error: Carga masiva: fin de archivo inesperado...` (igual que R9a) | No: RowData vacío |
| R13 | Solo cabecera | RowData queda vacío | `Completado`, 0 líneas | Vacía el RowData |
| R13c | Fichero vacío (0 bytes) | RowData queda vacío | `Completado`, **-1** líneas | Vacía el RowData |
| R14 | Códigos `CAFÉ`/`PEÑA` en ANSI (Windows-1252), UTF-8 y UTF-8 con BOM; maestro con `CAFÉ`/`PEÑA` | Se importan **alterados** (ANSI: `CAF+`, `PEÐA`; UTF-8: `CAF+ë`, `PE+æA`): **no cruzan nunca** con el maestro | `Completado` | — |
| R14d | Fichero UTF-16 (Unicode) | Nada | `Error: Carga masiva: fin de archivo inesperado...` (igual que R9a) | No: RowData vacío |
| R15 | Mismo pedido + artículo + fecha repetido (3 y 2), otra fecha (1), otro pedido (4) | RowData: 4 filas. Pedido: 100/01-01 = **5** (suma), 100/02-01 = 1, 101/01-01 = 4. Ventas A1 = 10, órdenes = 2 (pedidos distintos) | `Completado`, 4 líneas | — |
| R16 | Total de líneas informado | `TotalLineas` = líneas del fichero − 1 (contadas con LF por el FormatFile), aunque no se hayan importado (R1b) ; en cualquier error se informa 0 | — | — |

Notas:
- Tipos de error: los de conversión (fecha, cantidad no numérica) detienen el SP; los de `NULL` y truncado solo descartan el lote de 10.000 en curso y el SP sigue con los siguientes (R6e). En ambos casos el usuario ve `Error: ...`.
- El fichero real `DPI\Content\Files\Rowdata.csv` (1.048.001 líneas) tiene cabecera, `;`, fechas dd/mm/aaaa y finales CRLF con un único salto final: es el formato que funciona.

## Defectos observados (no corregidos)

1. **CSV con finales de línea solo LF: «Completado» sin importar nada.** `FormatFile.xml` cuenta las líneas por LF (`TERMINATOR="\n"`), pero `BULK INSERT ... ROWTERMINATOR='\n'` espera CRLF; con un fichero LF todo el fichero es una sola «fila» y `FIRSTROW=2` no encuentra nada. Evidencia: R1b → `Completado`, `TotalLineas = 3`, 0 filas en RowData, y el RowData anterior borrado. Prueba: `RowData_DEFECTO_SoloLF_CompletadoSinFilas`. (La «CR final» de un CSV CRLF **no** es un problema: con CRLF la cantidad se lee limpia, R1.)
2. **Códigos de 11 a 50 caracteres: aceptados por el maestro e imposibles en RowData.** `Articulo.codigo` es varchar(50) pero `RowData.codProd` (y `pedido`) es varchar(10). Evidencia: M11d importa `ABCDEFGHIJK`; R6b con ese código → `Error: Los datos de cadena o binarios se truncarían.` (sin indicar columna ni línea). Pruebas: `Maestro_Longitudes_Codigo50Descripcion100`, `RowData_PedidoYCodigoHasta10Caracteres`.
3. **Importación de RowData no transaccional.** Cualquier error deja el RowData del proyecto vacío (el anterior ya se borró) o **parcial** (R6d: 10.000 filas; R6e: 6 filas) mientras el usuario solo ve «Error». Los calculados también se han borrado antes. Prueba: `RowData_ErrorEnUnLote_ImportacionParcial` y todas las de error (`ErrorYRowDataVacio`).
4. **Maestro con varias hojas en distinto orden de columnas.** `SqlBulkCopy` resuelve los nombres de columna con la primera hoja y en las siguientes usa la misma posición: si la 2ª hoja tiene `Descripcion, CodProd, Peso` el código y la descripción se **intercambian sin aviso** (M10f); con otros órdenes falla con un mensaje engañoso (M10e). Prueba: `Maestro_DEFECTO_HojaConColumnasIntercambiadas_SeImportaCruzada`.
5. **Una línea en blanco al final del CSV hace fallar toda la importación** con un mensaje técnico (`Carga masiva: fin de archivo inesperado...`), y una línea `;;;` también (R9a, R9d). Es fácil que ocurra al guardar desde Excel. Prueba: `RowData_LineasEnBlanco_Error`.
6. **Acentos y Ñ en códigos de RowData.** `BULK INSERT` sin `CODEPAGE` lee el fichero con la página OEM del servidor: en ANSI y en UTF-8 los caracteres acentuados se alteran y esos códigos no cruzan nunca con el maestro, sin aviso (R14). Prueba: `RowData_CodigosConTildeOEnie_NoCruzanEnNingunaCodificacion`.
7. **Menores:** fichero CSV vacío → `Completado` con **-1** líneas (R13c); sin cabecera se pierde la primera línea de datos sin aviso (R2b); un maestro con solo la cabecera borra el maestro y lo da por «Completado» (M13); códigos numéricos decimales de Excel se guardan con la coma de la cultura del servidor (`2,5`, M8); mensajes de error técnicos en inglés o de SQL Server (`Invalid file signature.`, `ColumnName`, `DBNull.Value`, `cliente bcp`).

## Reglas para el usuario

### Maestro de artículos (Excel .xlsx)
1. Debe ser un libro de Excel real (`.xlsx`); un CSV o texto renombrado da `Error: Invalid file signature.`
2. **Fila 1 = cabecera**, sin títulos encima. Debe contener exactamente las columnas `CodProd`, `Descripcion` (sin tilde) y `Peso`, sin espacios antes o después del nombre. Mayúsculas/minúsculas dan igual. Puede haber otras columnas y en cualquier orden: se ignoran.
3. Se importan **todas las hojas** del libro. Si hay más de una, todas deben tener la **misma cabecera en el mismo orden** que la primera; no deje hojas de notas ni con otras columnas (las hojas totalmente vacías se ignoran).
4. **CodProd**: obligatorio, único en todo el libro (no distingue mayúsculas ni espacios finales: `A1`, `a1` y `A1 ` son el mismo código). Máximo 50 caracteres, **pero para que pueda aparecer en el RowData debe tener como máximo 10**. Escríbalo como texto si tiene ceros a la izquierda (`0002`); un número `2` se guarda como `2`. Evite espacios al principio, tildes y Ñ si el código ha de cruzar con un CSV.
5. **Descripcion**: obligatoria, máximo 100 caracteres.
6. **Peso**: obligatorio, número entero (si tiene decimales se redondea: 2,7 → 3; los ,5 al par: 2,5 → 2, 3,5 → 4). No puede estar vacío, ni ser texto no numérico (tampoco «2,5» escrito como texto). Se aceptan negativos (no tienen sentido).
7. Sin filas vacías entre datos (una fila vacía en medio da `Error: La columna 'codigo' no admite DBNull.Value.`). Las filas vacías al final se ignoran.
8. Importar el maestro **sustituye** el maestro entero del proyecto y borra los resultados calculados (habrá que volver a ubicar); el RowData se conserva. Si hay cualquier error **no cambia nada**. Un libro con solo la cabecera deja el maestro vacío.

### Datos de pedidos – RowData (CSV)
1. Texto con separador **`;`**, finales de línea **Windows (CRLF)** —los que genera Excel en Windows («CSV (delimitado por punto y coma)»)—. Con finales Unix (LF) el programa dice «Completado» pero no importa nada.
2. **La primera línea siempre se descarta**: debe ser la cabecera (el texto da igual). Si el fichero no tiene cabecera se perderá la primera línea de datos.
3. Exactamente **4 columnas por orden**: fecha; pedido; código de producto; cantidad. Ni más ni menos, sin `;` al final, sin comillas.
4. **Fecha**: día/mes/año con año de 4 cifras (`01/01/2023` o `1/1/2023`; también vale `-` o `.` como separador; una hora detrás se ignora). No vale `2023-01-01`, ni año de 2 cifras, ni fechas imposibles, ni vacía.
5. **Pedido**: obligatorio, máximo **10 caracteres**.
6. **Código de producto**: máximo **10 caracteres**; debe coincidir con un `CodProd` del maestro (no importan mayúsculas ni espacios finales; sí importan ceros a la izquierda, espacios iniciales y acentos). **Sin tildes ni Ñ**: se leen alterados y no cruzan. Las líneas cuyo código no está en el maestro se guardan pero **se ignoran sin aviso** al calcular pedidos y ventas.
7. **Cantidad**: número entero, sin decimales ni separador de miles (`1,5`, `1.5`, `1.000` dan error) y no vacía. Se aceptan negativos (restan ventas).
8. **Sin líneas en blanco** ni líneas `;;;` en ningún sitio, **tampoco al final** (el último salto de línea es opcional).
9. Las líneas repetidas (mismo pedido, producto y fecha) se suman.
10. Importar el RowData **borra antes el RowData anterior y los resultados calculados**, también si la importación falla: tras un error el proyecto se queda sin RowData (o con una parte, en ficheros de más de 10.000 líneas). Corrija el fichero y vuelva a importarlo entero.
