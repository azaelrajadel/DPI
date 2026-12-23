# Informe Tarea 3: procedimientos con @idProyecto, copiar y eliminar

Status: DONE

## Archivos
- Creado: `D:\DESARROLLO\DPI\SQL\2026-12-18_proyectos_sp.sql` (UTF-8, solo ASCII: se quitaron las tildes de comentarios/PRINT para que sqlcmd sin `-f 65001` no las corrompa).
- No se ha modificado `SQL\tests\test_aislamiento.sql`: todas sus aserciones coinciden con la semantica antigua (comprobado: pares A<B una vez -> P1=3, P2=4; Top20 = CAST(20% AS INT) de articulos con ventas>0 y ordenes>0 -> 1; ventas = SUM(cantidad): P1=21, P2=26).
- Ficheros temporales de prueba (fuera del proyecto): scratchpad `test_import.sql`, `test_ubic.sql`; CSV en `C:\Users\Public\dpi_test_import` (borrado).

## Que se hizo
Script con 9 `CREATE OR ALTER PROCEDURE` (un lote `GO` cada uno), idempotente.

| SP | Firma | Cambios respecto al original |
|---|---|---|
| sp_ImportarRowDataDesdeCSV | (@idProyecto int, @rutaArchivo nvarchar(255), @formatoArchivo nvarchar(MAX)) | Fila ImportProgress del proyecto: UPDATE a 0/0 si existe, si no INSERT (0,0). `TRUNCATE RowData` -> `DELETE ... WHERE idProyecto`. Mantiene READ UNCOMMITTED, conteo con OPENROWSET+FORMATFILE, #TempData, BULK INSERT por lotes de 10000 desde la fila 2, CONVERT(date, fecha, 103), INSERT con idProyecto, progreso `WHERE idProyecto`. Sin transaccion explicita (como el original; la app lee el progreso con NOLOCK). Anadido: comillas simples escapadas en las rutas del SQL dinamico. |
| TransfRowDataToPedidos | (@idProyecto int) | DELETE Pedido del proyecto + INSERT desde vPedidos `WHERE idProyecto` con mismo GROUP BY; en transaccion TRY/CATCH/THROW. |
| sp_ActualizarVentasYPedidos | (@idProyecto int) | Subconsulta de Pedido `WHERE idProyecto` y UPDATE `WHERE A.idProyecto`. Misma transaccion/PRINT/THROW. |
| sp_RelacionarProductos | (@idProyecto int) | DELETE Calc del proyecto; self-join de Pedido con t1 y t2 filtrados por proyecto, A<B, COUNT(*). |
| sp_IndicadoresTop20 | (@idProyecto int) | DELETE del proyecto; Parametros `WHERE idProyecto` (antes TOP 1); conteo y SELECT de Articulo por proyecto; INSERT con idProyecto; en transaccion. |
| sp_ActualizarUbicaciones | (@idProyecto int, @UltimaUbicacion int) | CTE y UPDATE filtrados por proyecto; llama a `sp_ActualizarDistanciaIndicadoresRelMixtas @idProyecto`; en transaccion. |
| sp_ActualizarDistanciaIndicadoresRelMixtas | (@idProyecto int) | `WHERE irm.idProyecto` y ambos JOIN de Articulo con `idProyecto = @idProyecto`. |
| sp_CopiarProyecto | (@idOrigen int, @idDestino int) | Nuevo (ver abajo). |
| sp_EliminarProyecto | (@idProyecto int) | Nuevo: en una transaccion borra CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20, Pedido y Proyecto (cascada: Articulo, RowData, Parametros, ImportProgress). Proyecto inexistente: no hace nada. |

Revision del filtro de proyecto (requisito c): cada DELETE/UPDATE/INSERT..SELECT filtra por proyecto la tabla destino y todas las tablas de sus JOIN/subconsultas (Pedido t1 y t2; Articulo a y b; Articulo y subconsulta de Pedido; vPedidos por Articulo.idProyecto, que la vista ya iguala con RowData.idProyecto).

### sp_CopiarProyecto (decisiones)
- Valida: origen y destino distintos y no nulos (50010), origen existe (50011), destino existe (50012), destino sin datos en Articulo/RowData/Pedido/Calc/RelMixtas/Top20 (50013). Nunca borra datos del destino salvo su fila de Parametros/ImportProgress, que sustituye.
- Una transaccion (XACT_ABORT ON + TRY/CATCH/THROW). Articulo via `MERGE ... ON 1=0 ... OUTPUT src.id, inserted.id INTO #map`; RowData (ORDER BY linea), Pedido, CalcIncidenciaConjunta, IndicadoresRelMixtas (A/B y descripciones tal cual, solo ids remapeados), IndicadoresTop20 remapeados con #map.
- Parametros: se copia la fila del origen (sustituye la del destino si la hubiera, p. ej. creada con valores por defecto al crear el proyecto). Si el origen no tiene, el destino queda como esta.
- ImportProgress: **se copia** la fila del origen (describe el RowData copiado: totalLineas); si el origen no tiene, no se crea (sp_ImportarRowDataDesdeCSV la crea cuando hace falta).
- Nota: MERGE no garantiza que los ids nuevos conserven el orden relativo de los viejos, asi que en la copia de CalcIncidenciaConjunta podria no cumplirse idArticuloA < idArticuloB. Es inocuo: el unico consumidor (clsRowDataHandler) rellena la matriz simetricamente y la PK (A,B) no puede colisionar (remapeo biyectivo). En IndicadoresRelMixtas A/B tienen significado (A = Top20) y se conserva.

## Verificacion

RED (antes, SP antiguos):
```
sqlcmd -S localhost -E -C -d DPI -b -i SQL/tests/test_aislamiento.sql
El procedimiento TransfRowDataToPedidos no tiene parametros y se han proporcionado argumentos.
El procedimiento sp_ActualizarVentasYPedidos no tiene parametros y se han proporcionado argumentos.
El procedimiento sp_RelacionarProductos no tiene parametros y se han proporcionado argumentos.
El procedimiento sp_IndicadoresTop20 no tiene parametros y se han proporcionado argumentos.
Mensaje 50001 ... Linea 91: P2 deberia tener 6 filas en Pedido tras TransfRowDataToPedidos
exit=1
```

Script de SP ejecutado dos veces con -b:
```
sqlcmd -S localhost -E -C -d DPI -b -i 2026-12-18_proyectos_sp.sql   -> run1 exit=0
sqlcmd -S localhost -E -C -d DPI -b -i 2026-12-18_proyectos_sp.sql   -> run2 exit=0
```

GREEN (ejecutado dos veces, tras el script y al final):
```
Actualizacion completada con exito.
Actualizacion completada con exito.
test_aislamiento: OK
test exit=0
```

Firmas comprobadas en sys.parameters: todas coinciden (rutaArchivo nvarchar 510 bytes = 255, formatoArchivo nvarchar(-1) = MAX).

Importacion real (BULK INSERT) probada: CSV de 3 lineas + cabecera (CRLF, `;`, fechas dd/mm/aaaa) y copia de `DPI\Content\Files\FormatFile.xml` en `C:\Users\Public\dpi_test_import`. Proyectos IMP_A e IMP_B (B con 1 fila RowData y ImportProgress 100/1). Se importo dos veces en A (la segunda reimporta y reutiliza la fila de progreso):
```
10 196628 O1 A1 2026-01-15 5
10 196629 O1 A2 2026-01-15 3
10 196630 O2 A1 2025-12-31 2
11 196624 X  Y  2020-01-01 9      <- B intacto
ImportProgress: A 100/3, B 100/1  <- B intacto
test_import: OK
```
Despues se eliminaron con sp_EliminarProyecto (que asi quedo probado sin transaccion externa) y se borro la carpeta.

Prueba extra (en transaccion con ROLLBACK) de sp_ActualizarUbicaciones/distancias y del rechazo de copia: A recibe ubicaciones 11,12 para sus articulos sin ventas y distancia 10; B no cambia (ubicacion 0, distancia -1); `sp_CopiarProyecto A->B` con B con datos lanza 50013 y deja @@TRANCOUNT = 1 (no rompe la transaccion del llamante en cuanto a conteo). `test_ubic: OK`.

Sin filas de prueba en la BD real:
```
Proyecto|Articulo|RowData|Pedido|Calc|RelMixtas|Top20|Parametros|ImportProgress
0|0|0|0|0|0|0|0|0
```

## Autorrevision
- Completitud: 9 SP con firmas exactas; script idempotente; test verde; importacion probada con fichero real.
- Transaccionalidad: SP multisentencia con BEGIN TRAN + CATCH (ROLLBACK si @@TRANCOUNT>0) + THROW; ninguna transaccion queda abierta. La importacion conserva el comportamiento por lotes sin transaccion (decision consciente: progreso visible y sin bloquear RowData durante importaciones largas).
- YAGNI: no se anaden SP ni columnas extra; unico anadido defensivo: escape de comillas en rutas y validaciones de sp_CopiarProyecto.

## Dudas / avisos para tareas siguientes
- La aplicacion (clsIS_Rowdata.cs) aun llama a `EXEC sp_ImportarRowDataDesdeCSV @rutaArchivo, @formatoArchivo` y hace `UPDATE ImportProgress` sin filtro; el resto del C# llama a los SP sin @idProyecto (clsIndicadores hace `TRUNCATE TABLE IndicadoresRelMixtas`). Hasta la tarea de la aplicacion, la web quedara rota (esperado).
- sp_CopiarProyecto exige destino vacio: el controlador `Copiar` debe crear el Proyecto destino (puede crear su fila de Parametros por defecto; se sobrescribe) y luego llamar al SP.
