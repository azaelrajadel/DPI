# Datos de prueba de las importaciones de DPI

Juego de ficheros **sintéticos** (ningún dato real de clientes) para probar a mano todas las importaciones de DPI:
el **maestro de artículos** (Excel) y el **RowData de pedidos** (CSV). Esta carpeta está fuera del proyecto web y no se publica.

> **Aviso:** cada importación **REEMPLAZA** el maestro o el RowData del **proyecto abierto** (y borra sus datos
> calculados). Use siempre un **proyecto de prueba** creado para esto, nunca el proyecto de un cliente.

## Regenerar los ficheros

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:\DESARROLLO\DPI\DatosPrueba\Generar-DatosPrueba.ps1
```

Parámetros (todos opcionales): `-Salida` (carpeta; por defecto la del script), `-FilasRowData` (por defecto 1000000),
`-Articulos` (por defecto 800) y `-Semilla` (por defecto 20261223). La generación es determinista: con los mismos
parámetros los 31 ficheros salen idénticos byte a byte. Tarda unos 13-16 s en este equipo (RowData_01: ~11 s) y al
terminar muestra un resumen. Sin dependencias externas (PowerShell 5.1 y .NET Framework).

**Todos los números de este documento corresponden a los parámetros por defecto.** Si se generan con otros parámetros,
las pruebas automáticas (`DPI.Tests\DatosPruebaTests.cs`, categoría `DatosPrueba`) fallarán en los recuentos.

## Orden de uso recomendado

1. **Crear un proyecto de prueba** (por ejemplo «Pruebas importación») y abrirlo.
2. **Importar `Maestro_01_valido.xlsx`** (Maestro de Artículos > Importar). Esperado: «El archivo se importó de manera
   exitosa», *Total de líneas* = **800**, sin avisos.
3. **Importar `RowData_01_valido_grande.csv`** (RowData > Importar; tarda unos minutos: validación y luego importación)
   o, para ir rápido, `RowData_02_valido_pequeno.csv`. Esperado: «Importación completada.», *Total de líneas* =
   **1.000.000** (o **2.000**).
4. **Actualizar las tablas.** Esperado, debajo de la tabla, el aviso de descartes:
   - con RowData_01: «**9.944 líneas de RowData se han descartado porque su código de producto no está en el Maestro de Artículos.**»
   - con RowData_02: «**15 líneas de RowData se han descartado porque su código de producto no está en el Maestro de Artículos.**»
   - con RowData_03 a 07: sin aviso (0 descartes).
5. **Parámetros:** revisar y guardar los parámetros del almacén del proyecto.
6. **Algoritmo:** ejecutar la optimización y comprobar que termina y que los resultados muestran los artículos más
   vendidos (los códigos especiales `CAÑA01`, `0042`, el código de 50 caracteres, etc. deben aparecer con ventas).
7. **Recorrer los ficheros `*_ERR_*`** (tabla de abajo): cada uno debe fallar con el mensaje indicado y **no cambiar
   nada**: el *Total de líneas* del maestro sigue en 800 y el del RowData en 1.000.000 (o 2.000).
8. Probar el resto de ficheros válidos (Maestro_02 a 06, RowData_03 a 07). Cada uno reemplaza los datos: al terminar,
   vuelva a importar `Maestro_01_valido.xlsx` y el RowData que quiera dejar, y repita *Actualizar*.
   - `Maestro_05` contiene los 800 artículos del Maestro_01: con RowData_01 los descartes siguen siendo 9.944.
   - `Maestro_06` no comparte códigos con los RowData: con RowData_01 se descartarían las 1.000.000 líneas.
   - `Maestro_03` y `Maestro_04` tienen exactamente los mismos 800 artículos (código, descripción y peso) que el Maestro_01.

## Ficheros válidos

### Maestros (Excel .xlsx)

| Fichero | Tamaño | Artículos | Qué prueba | Resultado esperado |
|---|---:|---:|---|---|
| `Maestro_01_valido.xlsx` | 22.214 B | 800 | Hoja `Articulos` con `CodProd`, `Descripcion`, `Peso`. 40 familias x 20 artículos (`ART0001`...`ART0790` + 10 especiales), descripciones en español con tildes y Ñ, pesos enteros 1-2500. Especiales: `CAÑA01`, `PIÑA02`, `ÁCIDO03`, `CAFÉ09`, `MUÑECA10` (tildes/Ñ), `0042` y `0007` (ceros a la izquierda, celda de texto), `REF-ESPECIAL-20CHARS` (20 caracteres), `CODIGO-DE-CINCUENTA-CARACTERES-EXACTOS-ZZZZZZZZZZZ` (50 caracteres), `DESC100` (descripción de 100 caracteres exactos). | «El archivo se importó de manera exitosa», Total de líneas 800, sin avisos. |
| `Maestro_02_avisos_peso.xlsx` | 22.221 B | 800 | Mismos artículos; 30 pesos decimales en celdas numéricas (3 veces cada uno de 0,33 · 0,5 · 2,5 · 3,5 · 524,6 · 0,25 · 1,5 · 12,4 · 99,9 · 7,45) y 10 pesos 0. Redondeo al entero más próximo, los ,5 alejándose del cero (0,5→1; 2,5→3; 3,5→4; 0,33→0; 0,25→0). | Importa con **2 avisos**: «30 artículos tenían un peso con decimales y se han redondeado al entero más próximo.» y «16 artículos han quedado con peso 0.» (10 pesos 0 + 6 decimales que redondean a 0: 3 x 0,33 y 3 x 0,25). |
| `Maestro_03_columnas_extra_y_orden.xlsx` | 43.341 B | 800 | Hoja `Catálogo 2023` con cabeceras `Peso`, `DESCRIPCIÓN`, `Tipo producto`, ` codprod ` (con espacios), `Circuito`, `Und caja`, `EAN UNIDAD`. | Éxito, 800 artículos (iguales al Maestro_01). |
| `Maestro_04_varias_hojas.xlsx` | 23.546 B | 800 | Hoja `Almacen Norte` (400 artículos, orden estándar), hoja `Almacen Sur` (400 artículos distintos, columnas `Descripcion`, `Peso`, `CodProd`) y hoja `Notas vacía` sin nada. | Éxito, 800 artículos; la hoja vacía se ignora. |
| `Maestro_05_grande_12000.xlsx` | 373.780 B | 12.000 | Los 800 del Maestro_01 + 11.200 `EXT00001`...`EXT11200` (más de 2 lotes de inserción de 5.000). | Éxito, Total de líneas 12.000. |
| `Maestro_06_codigos_numericos.xlsx` | 6.346 B | 200 | 100 códigos en celdas **numéricas** (1001...1100) intercalados con 100 de texto (`TXT-001`...`TXT-100`). | Éxito, 200 artículos; los numéricos se guardan sin decimales (`1001`). |

### RowData (CSV, `;`, cabecera `Dia pedido;Pedido;CodProd;Unidades`)

UTF-8 con BOM y CRLF salvo que se indique otra cosa. *Líneas físicas* incluye la cabecera y las líneas en blanco.

| Fichero | Tamaño | Líneas físicas | Líneas de datos | Pedidos | Qué prueba | Resultado esperado |
|---|---:|---:|---:|---:|---|---|
| `RowData_01_valido_grande.csv` | 31.894.330 B (30,4 MB) | 1.000.001 | 1.000.000 | 122.591 | Fechas 01/01/2023-31/12/2023 en orden; pedidos 23000001...23122591 de 1 a 12 líneas (media ~8,2); cada pedido tiene una familia principal (70 % de sus líneas); ventas sesgadas (Zipf: pocos artículos muy vendidos); cantidades 1-200 con ~1 % de negativas (-1 a -20, devoluciones); **9.944 líneas** (~1 %) con códigos `XXX0001`...`XXX0200` que no están en el maestro; incluye los 10 especiales (p. ej. `CAÑA01` 22.169 veces, código de 50 caracteres 679, `CAFÉ09` 268, `0042` 3.399). | «Importación completada.», Total de líneas 1.000.000. Al Actualizar con Maestro_01: «9.944 líneas de RowData se han descartado porque su código de producto no está en el Maestro de Artículos.» |
| `RowData_02_valido_pequeno.csv` | 63.848 B | 2.001 | 2.000 | 243 | Mismo estilo, importación rápida; 15 líneas `XXX`. | Total de líneas 2.000. Al Actualizar: «15 líneas de RowData se han descartado...». |
| `RowData_03_valido_20000.csv` | 637.658 B | 20.001 | 20.000 | 2.471 | Más de un lote interno; todos los códigos están en el Maestro_01. | Total de líneas 20.000; sin descartes. |
| `RowData_04_formatos_toleradas.csv` | 10.167 B | 321 | 300 | 130 | Finales **LF**; 15 líneas en blanco intercaladas, una `;;;`, una de solo espacios y 3 en blanco al final; `;` final; `; ;` sobrantes vacíos; `"ART0001"` y todos los campos entre comillas; `;` dentro de comillas (`"26000004;B"`); fechas `1/1/2023` sin ceros; `+5`; espacios alrededor; códigos en minúsculas (cruzan por la collation `Modern_Spanish_CI_AS`). | Total de líneas 300; sin descartes. |
| `RowData_05_ANSI_tildes.csv` | 6.740 B | 201 | 200 | 50 | **Windows-1252 sin BOM**. Pedidos `AÑO23-0001`...`AÑO23-0050`; la mitad de las líneas con `CAÑA01`, `PIÑA02`, `ÁCIDO03`, `CAFÉ09`, `MUÑECA10`. | Total de líneas 200; tildes y Ñ bien leídas; sin descartes. |
| `RowData_06_UTF8_tildes.csv` | 7.040 B | 201 | 200 | 50 | El mismo contenido en **UTF-8 sin BOM**. | Igual que el 05. |
| `RowData_07_UTF16_tildes.csv` | 13.482 B | 201 | 200 | 50 | El mismo contenido en **UTF-16 LE con BOM**. | Igual que el 05. |

## Ficheros con error

En todos ellos el resultado esperado es que **no se importa nada**: el maestro anterior (o el RowData y los datos
calculados anteriores) se mantienen intactos. Compruébelo con el *Total de líneas* antes y después.

### Maestros con error

El mensaje aparece en la ventana de error de la importación del maestro.

| Fichero | Tamaño | Qué prueba | Mensaje exacto | Efecto |
|---|---:|---|---|---|
| `Maestro_ERR_01_duplicados.xlsx` | 2.805 B | Hoja1: `A1`, `B2`, `a1`, `C3`, `A1 `; Hoja2: ` B2`, `D4`, `c3` (duplicados por mayúsculas, espacios y entre hojas). | `Error: El maestro contiene códigos de artículo duplicados: A1, B2, C3. No se ha importado nada; el maestro anterior se mantiene.` | Nada se importa; se mantiene el maestro anterior. |
| `Maestro_ERR_02_sin_columna_Peso.xlsx` | 2.324 B | Cabecera `CodProd`, `Descripcion`, `Kilos`. | `Error: La hoja «Articulos» no tiene las columnas obligatorias CodProd, Descripcion y Peso.` | Ídem. |
| `Maestro_ERR_03_pesos_invalidos.xlsx` | 2.371 B | Filas 3-6: peso `abc`, `2,5` escrito como texto, `-3`, vacío. | `Error: El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. Hoja «Articulos», fila 3: el peso «abc» no es un número; Hoja «Articulos», fila 4: el peso «2,5» no es un número; Hoja «Articulos», fila 5: el peso no puede ser negativo; Hoja «Articulos», fila 6: el peso está vacío.` | Ídem. |
| `Maestro_ERR_04_codigo_y_descripcion.xlsx` | 2.346 B | Fila 3 sin código, fila 4 código de 51, fila 5 sin descripción, fila 6 descripción de 101. | `Error: El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. Hoja «Articulos», fila 3: el código está vacío; Hoja «Articulos», fila 4: el código supera los 50 caracteres; Hoja «Articulos», fila 5: la descripción está vacía; Hoja «Articulos», fila 6: la descripción supera los 100 caracteres.` | Ídem. |
| `Maestro_ERR_05_solo_cabecera.xlsx` | 2.149 B | Solo la fila 1. | `Error: El archivo no contiene artículos.` | Ídem. |
| `Maestro_ERR_06_columna_repetida.xlsx` | 2.351 B | Dos columnas `Peso`. | `Error: La hoja «Articulos» tiene la columna Peso repetida.` | Ídem. |
| `Maestro_ERR_07_mas_de_10_errores.xlsx` | 2.424 B | 13 filas con error (2 a 14): peso negativo, código vacío y peso `kg`, por turnos. | `Error: El archivo contiene errores y no se ha importado nada; el maestro anterior se mantiene. Hoja «Articulos», fila 2: el peso no puede ser negativo; Hoja «Articulos», fila 3: el código está vacío; Hoja «Articulos», fila 4: el peso «kg» no es un número; Hoja «Articulos», fila 5: el peso no puede ser negativo; Hoja «Articulos», fila 6: el código está vacío; Hoja «Articulos», fila 7: el peso «kg» no es un número; Hoja «Articulos», fila 8: el peso no puede ser negativo; Hoja «Articulos», fila 9: el código está vacío; Hoja «Articulos», fila 10: el peso «kg» no es un número; Hoja «Articulos», fila 11: el peso no puede ser negativo (y 3 más).` | Ídem. |
| `Maestro_ERR_08_no_es_excel.xlsx` | 108 B | Fichero de texto con la extensión `.xlsx`. | `Error: El archivo no es un libro de Excel válido (.xls, .xlsx o .xlsm).` | Ídem. |

### RowData con error

El mensaje aparece en el panel *Estado de la Ejecución de la Importación*.

| Fichero | Tamaño | Líneas físicas | Qué prueba | Mensaje exacto | Efecto |
|---|---:|---:|---|---|---|
| `RowData_ERR_01_fechas.csv` | 335 B | 11 | Fechas `2023-01-01` (línea 3), `01-01-2023` (5), `31/02/2023` (6), `01/13/2023` (8), vacía (9), `01/01/2023 10:30` (10). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: la fecha «2023-01-01» no tiene el formato dd/mm/aaaa; Línea 5: la fecha «01-01-2023» no tiene el formato dd/mm/aaaa; Línea 6: la fecha «31/02/2023» no tiene el formato dd/mm/aaaa; Línea 8: la fecha «01/13/2023» no tiene el formato dd/mm/aaaa; Línea 9: la fecha «» no tiene el formato dd/mm/aaaa; Línea 10: la fecha «01/01/2023 10:30» no tiene el formato dd/mm/aaaa.` | Nada se importa; se mantienen el RowData y los datos calculados anteriores. |
| `RowData_ERR_02_cantidades.csv` | 263 B | 8 | Cantidades `1,5`, `1.5`, `abc`, vacía, `2147483648` (líneas 3 a 7). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: la cantidad «1,5» no es un número entero; Línea 4: la cantidad «1.5» no es un número entero; Línea 5: la cantidad «abc» no es un número entero; Línea 6: la cantidad «» no es un número entero; Línea 7: la cantidad «2147483648» no es un número entero.` | Ídem. |
| `RowData_ERR_03_columnas.csv` | 193 B | 6 | 3 columnas (línea 3), 5 columnas con contenido (5), separador coma (6). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 3; Línea 5: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 5; Línea 6: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 1.` | Ídem. |
| `RowData_ERR_04_vacios_y_largos.csv` | 293 B | 7 | Pedido vacío (3), código vacío (4), pedido de 51 (5), código de 51 (6). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: el número de pedido está vacío; Línea 4: el código de producto está vacío; Línea 5: el número de pedido supera los 50 caracteres; Línea 6: el código de producto supera los 50 caracteres.` | Ídem. |
| `RowData_ERR_05_vacio.csv` | 0 B | 0 | Fichero vacío. | `Error: El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).` | Ídem. |
| `RowData_ERR_06_solo_cabecera.csv` | 39 B | 1 | Solo la cabecera. | `Error: El archivo no contiene líneas de datos (está vacío o solo tiene la cabecera).` | Ídem. |
| `RowData_ERR_07_error_tardio_20000.csv` | 638.427 B | 20.001 | 20.000 líneas de datos (2.500 pedidos) con **un solo** error, en la línea **15.000** (fecha `31/04/2023`): prueba el todo o nada. | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 15000: la fecha «31/04/2023» no tiene el formato dd/mm/aaaa.` | Ídem (ninguna de las 19.999 líneas válidas se importa). |
| `RowData_ERR_08_mas_de_10_errores.csv` | 939 B | 31 | 15 errores en las líneas impares 3 a 31: cantidad `x` y fecha `2023/01/01`, por turnos. | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: la cantidad «x» no es un número entero; Línea 5: la fecha «2023/01/01» no tiene el formato dd/mm/aaaa; Línea 7: la cantidad «x» no es un número entero; Línea 9: la fecha «2023/01/01» no tiene el formato dd/mm/aaaa; Línea 11: la cantidad «x» no es un número entero; Línea 13: la fecha «2023/01/01» no tiene el formato dd/mm/aaaa; Línea 15: la cantidad «x» no es un número entero; Línea 17: la fecha «2023/01/01» no tiene el formato dd/mm/aaaa; Línea 19: la cantidad «x» no es un número entero; Línea 21: la fecha «2023/01/01» no tiene el formato dd/mm/aaaa (y 5 más).` | Ídem. |
| `RowData_ERR_09_linea_demasiado_larga.csv` | 70.122 B | 4 | Línea 3 de 70.021 caracteres (más de 65.536). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 3: es demasiado larga (más de 65.536 caracteres).` | Ídem. |
| `RowData_ERR_10_comilla_sin_cerrar.csv` | 162 B | 5 | Línea 4: `01/07/2023;"2300603;ART0003;5` (la comilla abierta llega hasta el final de la línea: 2 columnas). | `Error: El archivo contiene errores y no se ha importado nada; los datos anteriores se mantienen. Línea 4: se esperaban 4 columnas (fecha;pedido;código;cantidad) y hay 2.` | Ídem. |

## Resumen de cifras (parámetros por defecto)

- Artículos: Maestro_01 = 800 · Maestro_02 = 800 · Maestro_03 = 800 · Maestro_04 = 800 (400 + 400) · Maestro_05 = 12.000 · Maestro_06 = 200.
- RowData_01: 1.000.000 líneas de datos, 122.591 pedidos, **9.944 líneas descartadas** al Actualizar con el Maestro_01 (o el Maestro_05).
- RowData_02: 2.000 líneas, 243 pedidos, 15 descartadas. RowData_03: 20.000 líneas, 2.471 pedidos, 0 descartadas.
- RowData_04: 300 líneas, 130 pedidos. RowData_05/06/07: 200 líneas, 50 pedidos cada uno.
- Maestro_02: **30 pesos redondeados** y **16 pesos 0** (regla 0,5 → 1).

## Verificación automática

`DPI.Tests\DatosPruebaTests.cs` (categoría `DatosPrueba`) pasa todos estos ficheros por los validadores reales de la
aplicación (`MaestroExcel.LeerExcel`/`Validar` y `RowDataCsv.Validar`/`Filas`), sin tocar la BD, y compara recuentos,
avisos y mensajes con los de este documento; comprueba también que los códigos de los RowData están en el Maestro_01
(salvo los `XXX`) y que el Maestro_01 se abre con ClosedXML. Si esta carpeta no existe, las pruebas quedan inconclusas.

```
vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll /TestCaseFilter:"TestCategory=DatosPrueba"
```
