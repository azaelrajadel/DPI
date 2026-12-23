# Correccion de los defectos de las importaciones de DPI

Fecha: 2026-12-23. Origen: los defectos observados al verificar las importaciones con ficheros reales
(`docs\superpowers\ayuda\verificacion-importaciones.md`, pruebas `DPI.Tests\ImportacionEstructuraTests.cs`).
El usuario pidio corregir los errores ("si, soluciona los errores"). Las decisiones de abajo son mias y reversibles
(salvo el ensanchado de columnas, que es no destructivo e idempotente).

## Objetivos
1. **RowData todo-o-nada**: si la importacion falla por cualquier motivo, el RowData y los datos calculados del proyecto quedan EXACTAMENTE como estaban.
2. Que el CSV funcione con finales de linea CRLF **y** LF, con lineas en blanco (se ignoran), con tildes/Ñ (UTF-8 con o sin BOM, y ANSI/Windows-1252) y con campos entre comillas.
3. Errores claros **con numero de linea y causa** (nada de "Carga masiva: fin de archivo inesperado" ni "Los datos de cadena o binarios se truncarian"): hasta 10 errores y "(y N mas)".
4. Que no haya limites ocultos: `RowData.pedido` y `RowData.codProd` pasan de `varchar(10)` a `varchar(50)` (igual que `Articulo.codigo` y `Pedido.codigo`).
5. Maestro: cada hoja se valida por NOMBRE de cabecera (nunca por posicion); un libro/hoja sin filas de datos es un error claro y NO vacia el maestro; avisos al usuario cuando hay pesos con decimales (redondeados) o pesos que quedan en 0; "Total de lineas" se actualiza.
6. CSV vacio o solo cabecera -> error claro (hoy "Completado" con -1 lineas).
7. Defectos menores de pantalla/servidor (ver Tarea D).
8. Manual actualizado al nuevo comportamiento (Tarea E).

## No objetivos
- Cambiar el tipo de `Articulo.peso` (sigue siendo entero; se AVISA, no se rechaza: el algoritmo y los Excel dependen del entero).
- Cambiar la logica de calculo, el algoritmo, ni la estructura de proyectos.
- Borrar el SP `sp_ImportarRowDataDesdeCSV` (se deja en la BD, sin uso; evitar roturas).

## Decisiones de diseño
- **La importacion de RowData deja de usar BULK INSERT/OPENROWSET**: el CSV se lee en C# (la aplicacion ya guarda el fichero subido en una ruta temporal y lo borra en `finally`) en DOS pasadas:
  (1) validacion completa en streaming (sin tocar la BD): codificacion (UTF-8 estricto; si no es UTF-8 valido, Windows-1252; BOM respetado), cabecera = primera linea (se ignora su contenido, como hoy), lineas vacias o de solo `;` ignoradas, separador `;` con soporte de comillas, 4 campos, fecha `dd/mm/aaaa` (acepta `d/m/aaaa`, año de 4 cifras), pedido y codProd 1-50 caracteres no vacios, cantidad entero con signo; cuenta filas; si no hay filas de datos -> error;
  (2) solo si (1) no tiene errores: UNA transaccion que borra los calculados y el RowData del proyecto e inserta todo con `SqlBulkCopy`; cualquier fallo -> rollback.
  Ventajas: todo-o-nada real, errores con linea, sin dependencia de que SQL Server lea el fichero ni del permiso `ADMINISTER BULK OPERATIONS` (el `GRANT` del script `2026-12-22_permiso_carga_masiva.sql` deja de ser necesario para RowData).
- Progreso: 0-40 % validacion, 40-100 % insercion; cancelable (CancellationToken) con rollback.
- Mensajes con el formato `Error: <texto>`; el estado final correcto `Completado` con `TotalLineas`.
- El maestro conserva su transaccion unica; se corrige la validacion por hoja (un `SqlBulkCopy` nuevo por hoja o validacion de cabeceras por hoja antes de insertar).
- Aviso de descartes: tras "Actualizar tabla de pedidos", la pantalla informa de cuantas lineas de RowData se descartaron porque su producto no esta en el maestro (solo informativo).
- Una importacion con exito sigue borrando los calculados del proyecto (comportamiento existente).

## Criterios de aceptacion
A. Pruebas `ImportacionEstructuraTests` actualizadas al nuevo comportamiento: CSV con LF importa N filas; linea en blanco/`;;;` final ignorada; error en cualquier linea (incluido el lote 2 de un fichero >10.000 lineas) deja RowData y calculados intactos; codigos de 11-50 caracteres se importan y cruzan; tildes/Ñ en UTF-8, UTF-8 con BOM y ANSI cruzan con el maestro; CSV vacio/solo cabecera -> error; errores con numero de linea.
B. Maestro: hoja con columnas en otro orden se importa bien (o se rechaza con mensaje claro, nunca se intercambian datos en silencio); libro solo con cabecera -> error y maestro anterior intacto; aviso de pesos redondeados/cero visible en pantalla.
C. `MSBuild` sin errores; `vstest` verde; BD sin filas de prueba; scripts SQL idempotentes.
D. El manual (Importacion, Maestro, RowData, Mensajes, Variables) describe el comportamiento NUEVO (sin los "Cuidado" de defectos ya corregidos) y el lint de confidencialidad sigue verde.

## Tareas
- **A. Esquema y modelo**: script `SQL\2026-12-23_ajustes_importacion.sql` (idempotente: `RowData.pedido` y `codProd` a `varchar(50)`), `DPI.edmx` (SSDL y CSDL MaxLength) y clases; pruebas.
- **B. Importador de RowData en C#** (`clsIS_Rowdata.cs`, `RowDataController`, vista `Datos.cshtml`, extension `.csv` sin distinguir mayusculas, mensaje del servidor visible), + pruebas actualizadas.
- **C. Importador del maestro** (`clsIS_Articulo.cs`, vista `Articulo\Index.cshtml`: avisos, "Total de lineas", prefijo "Error:" unificado) + pruebas.
- **D. Defectos menores**: `Warehouse\Actualizar.cshtml` (id `tabIndicadores`), `RowDataController.RenderTableRows` (error 500 por Json sin AllowGet: respuesta controlada con mensaje legible y la vista lo muestra), `WarehouseController.UbicacionesXLS` (error HTTP real en vez de un .xlsx invalido) y aviso de lineas descartadas en Actualizar.
- **E. Manual**: actualizar las paginas de ayuda y las pruebas de ayuda.
