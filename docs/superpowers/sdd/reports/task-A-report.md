# Tarea A: esquema y modelo (RowData.pedido y codProd a varchar(50))

Estado: DONE_WITH_CONCERNS (2 pruebas existentes de ImportacionEstructuraTests en rojo por el ensanchado; se esperaba, las reescribe la Tarea B).

## Que se hizo
1. **Analisis previo de la BD** (antes del cambio):
   - `RowData.pedido` y `RowData.codProd`: varchar, max_length 10, NOT NULL, collation `Modern_Spanish_CI_AS` (igual que la BD).
   - Indices sobre RowData: solo `PK_RowData (linea)` e `IX_RowData_idProyecto (idProyecto)`; ninguno usa pedido/codProd.
   - Estadisticas sobre esas columnas: solo automaticas (`_WA_Sys_00000002/3_...`), que no bloquean `ALTER COLUMN`.
   - Vistas con SCHEMABINDING en la BD: ninguna.
   - Dependientes de RowData (`sys.sql_expression_dependencies`): `qRowData`, `vPedidos`, `sp_CopiarProyecto`, `sp_ImportarRowDataDesdeCSV`. Las vistas se refrescan con `sp_refreshview`; los SP no se ven afectados.
2. **Script** `SQL\2026-12-23_ajustes_importacion.sql`: `SET XACT_ABORT ON`, TRY/CATCH, una transaccion. Recorre en `sys.columns` las columnas pedido/codProd varchar con `max_length < 50` y ejecuta `ALTER TABLE dbo.RowData ALTER COLUMN [col] varchar(50) COLLATE <collation actual> NOT NULL` (collation leida de sys.columns, explicita para no cambiarla). Si hubo cambios, `sp_refreshview` de `qRowData` y `vPedidos`. Comprobacion final (THROW si no quedan las dos a >=50 NOT NULL). No toca datos.
3. **Modelo EF** `DPI\DPI.edmx`: MaxLength 10 -> 50 de pedido y codProd en SSDL (`RowData` y `qRowData`) y CSDL (`RowData` y `qRowData`): 8 atributos. MSL sin cambios. Las clases generadas (`RowData.cs`, `qRowData.cs`) no llevan atributos de longitud: sin cambios. BOM y CRLF del edmx conservados.
4. **Pruebas** nuevas en `DPI.Tests\ModeloEfTests.cs`:
   - `RowData_PedidoYCodProd_TienenLongitud50` (metadatos EF, CSpace y SSpace, RowData y qRowData).
   - `RowData_PedidoYCodProd_Varchar50EnBD` [BD] (sys.columns: varchar, NOT NULL, max_length 50).
   - `RowData_CodigosDe50Caracteres_IdaYVuelta` [BD]: proyecto `__corr__` creado fuera; dentro de `TransactionScope` sin Complete inserta por EF una fila con pedido y codProd de 50 caracteres (con Ñ), la relee por `RowData` y `qRowData`; comprueba que tras el rollback no queda; `sp_EliminarProyecto` en finally.
5. `SQL\tests\test_aislamiento.sql`: revisado, ningun literal depende de la longitud 10 (los `varchar(10)` que contiene son variables/etiquetas propias). Sin cambios; ejecutado: OK.

## RED (antes de ejecutar el script y antes de tocar el edmx)
```
vstest DPI.Tests.dll /Tests:RowData_PedidoYCodProd_TienenLongitud50,RowData_PedidoYCodProd_Varchar50EnBD,RowData_CodigosDe50Caracteres_IdaYVuelta
  Con error RowData_PedidoYCodProd_TienenLongitud50
   Error de Assert.AreEqual. Se esperaba <50>, pero es <10>. CSpace RowData.pedido
  Con error RowData_PedidoYCodProd_Varchar50EnBD
   Error de Assert.AreEqual. Se esperaba <50>, pero es <10>. pedido
  Con error RowData_CodigosDe50Caracteres_IdaYVuelta
   System.Data.Entity.Validation.DbEntityValidationException: Validation failed for one or more entities.
Pruebas totales: 3   Incorrecto: 3
```
(Tras el RED, la tabla Proyecto solo tenia el proyecto del usuario: el finally limpio.)

## Script (dos ejecuciones)
```
sqlcmd -S localhost -E -C -d DPI -b -i 2026-12-23_ajustes_importacion.sql
== Ejecucion 1
RowData.pedido ensanchada a varchar(50) (collation Modern_Spanish_CI_AS).
RowData.codProd ensanchada a varchar(50) (collation Modern_Spanish_CI_AS).
exit=0
== Ejecucion 2
RowData.pedido y RowData.codProd ya son varchar(50): sin cambios.
exit=0
```
Comprobacion:
```
name    max_length is_nullable collation_name
pedido  50         0           Modern_Spanish_CI_AS
codProd 50         0           Modern_Spanish_CI_AS
qRowData.pedido 50 / qRowData.codProd 50 / vPedidos.codigo 50 ; SELECT COUNT(*) FROM vPedidos -> 0 (consulta valida)
```
`sqlcmd -b -i SQL\tests\test_aislamiento.sql` -> `test_aislamiento: OK`.

## GREEN
MSBuild `DPI.sln -v:m`: sin errores (solo los avisos CS0168 preexistentes de clsRowDataHandler.cs y RowDataController.cs).

vstest completo:
```
Correctas IdaYVueltaProyectoArticuloYVistas
Correctas RowData_PedidoYCodProd_TienenLongitud50
Correctas RowData_PedidoYCodProd_Varchar50EnBD
Correctas RowData_CodigosDe50Caracteres_IdaYVuelta
Pruebas totales: 143   Correcto: 141   Incorrecto: 2
```

## Pruebas existentes que fallan por el ensanchado (NO editadas; las reescribe la Tarea B)
Ambas en `DPI.Tests\ImportacionEstructuraTests.cs`; fijaban el error de truncado de codigos de 11+ caracteres, que ya no se produce:
1. `RowData_PedidoYCodigoHasta10Caracteres` (linea 597): esperaba `Error: Los datos de cadena o binarios se truncarían...`, obtiene `Completado`.
2. `RowData_ErrorEnUnLote_ImportacionParcial` (linea 609): mismo mensaje esperado, obtiene `Completado` (provocaba el error del lote 2 con un codigo de 11 caracteres; la Tarea B debe provocar el fallo con otra causa).

## Estado de la BD tras las pruebas
`Proyecto`: solo `1061 Proyecto 1` (el del usuario, sin tocar). RowData y Articulo sin filas de prueba.

## Archivos tocados
- `D:\DESARROLLO\DPI\SQL\2026-12-23_ajustes_importacion.sql` (nuevo)
- `D:\DESARROLLO\DPI\DPI\DPI.edmx`
- `D:\DESARROLLO\DPI\DPI.Tests\ModeloEfTests.cs`

## Autorrevision / dudas
- Script idempotente y no destructivo; collation explicita; vistas refrescadas. El SP `sp_ImportarRowDataDesdeCSV` sigue con su tabla de staging propia (si la tuviera de 10) — fuera de alcance (Tarea B lo sustituye).
- La validacion de EF (MaxLength 50) ahora acepta 50 caracteres; >50 seguira fallando con DbEntityValidationException (comportamiento deseado).
