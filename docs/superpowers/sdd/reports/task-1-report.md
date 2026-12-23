# Informe Tarea 1 - Proyecto de pruebas y pruebas SQL (rojo)

Status: DONE

## Implementado
- `SQL\tests\test_aislamiento.sql`: dentro de BEGIN TRAN ... ROLLBACK, aserciones `IF ... THROW 50001`. Cubre: P1/P2, Parametros por defecto, articulos (A1 repetido entre proyectos OK; duplicado en P1 falla por indice unico, capturado con TRY/CATCH + SAVE TRAN), RowData poblado por INSERT directo, `TransfRowDataToPedidos`, `sp_ActualizarVentasYPedidos`, `sp_RelacionarProductos`, `sp_IndicadoresTop20` (todos con `@idProyecto`) para P1 y comprobacion de que P2 no cambia (Pedido/CalcIncidenciaConjunta/IndicadoresTop20 = 0, ventas = 0, RowData intacto), `sp_CopiarProyecto(@idOrigen,@idDestino)` (mismos conteos de articulos/pedidos/parametros, ids de articulo distintos, pedidos de P3 apuntan a articulos de P3), `sp_EliminarProyecto(@idProyecto)` (0 filas de P1 en las 8 tablas, P2 y P3 sin cambios).
- Desviacion menor: P1 lleva A1..A5 (no solo A1,A2), porque con <5 articulos con ventas el Top20 (20%) queda vacio y la comprobacion de P2 seria vacua. Se asierta P1: 6 Pedido, 3 CalcIncidenciaConjunta, 1 IndicadoresTop20, suma ventas 21.
- Se insertan filas auxiliares en `IndicadoresRelMixtas` e `ImportProgress` de P1 para que el borrado de las 8 tablas sea significativo (`ImportProgress` con IF NOT EXISTS por si la Tarea 2/3 crea la fila por defecto).
- `DPI.Tests\DPI.Tests.csproj` (csproj clasico ToolsVersion 15, net48, MSTest 1.2.0 por HintPath, ProjectReference a DPI.csproj, GUID {5C1D7A42-8E3B-4F6A-9B21-D4A7E0C93F18}), `DPI.Tests\app.config` (4 cadenas de conexion copiadas de Web.config + seccion entityFramework), `DPI.Tests\Properties\AssemblyInfo.cs`, `DPI.Tests\PruebaEntornoTests.cs` (1 test: el ensamblado DPI carga).
- `DPI.sln`: proyecto anadido (entrada + 4 lineas de configuracion).

## RED (Paso 2)
`sqlcmd -S localhost -E -C -d DPI -b -i SQL\tests\test_aislamiento.sql` -> exit 1:
`Mensaje 207, Nivel 16 ... El nombre de columna 'idProyecto' no es valido.` (repetido por cada referencia).
Esperado: aun no existen `Proyecto` ni las columnas `idProyecto`; fallo de compilacion del lote, no hay BEGIN TRAN abierto ni cambios en la BD. (Nota: el mensaje podria cambiar a "objeto Proyecto no valido" segun avance, igualmente rojo.)

## Build + test (Paso 3)
- `MSBuild DPI.Tests\DPI.Tests.csproj` -> `DPI -> DPI\bin\DPI.dll`, `DPI.Tests -> DPI.Tests\bin\Debug\DPI.Tests.dll`, sin errores.
- `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll` -> `Correctas EnsambladoDpiCarga [176 ms]`; Pruebas totales: 1, Correcto: 1.
- `MSBuild DPI.sln` completa sin errores (el proyecto web sigue compilando; no se modifico).

## Autorrevision
Completitud: todo el brief cubierto (salvo la ampliacion de articulos descrita). Disciplina: un solo test trivial, sin codigo extra. Datos reales de la BD no tocados.

## Dudas / notas
- El script asume que los SP estan en `dbo`, `Proyecto.idUsuario` es nvarchar(128) y que `Articulo` conserva columnas `peso, ventas, ordenes, ubicacion`; `sp_CopiarProyecto` recibe P3 ya creado (insertado en el script). Si la Tarea 3 decide que el SP crea el destino, hay que ajustar.
- `Parametros` se inserta con todas las columnas explicitas del brief.
- El script no se ha podido ejecutar en verde (depende de Tareas 2 y 3); su logica positiva queda sin validar.

## Fix round 1
Cambios:
- IMPORTANT 1: `SET XACT_ABORT OFF` en test_aislamiento.sql (comentario explicativo). Patron del duplicado (tabla temporal con indice unico + SAVE TRAN/TRY/CATCH) probado en tempdb: con OFF el script sigue (estado 1, inserta despues); con ON reproduce el error 3930.
- IMPORTANT 2: reescrito el flujo. P2 tiene 5 articulos y 3 pedidos con cantidades distintas (Pedido 6, Calc 4, Top20 1, ventas 26) y filas en IndicadoresRelMixtas. Se procesa primero P2, se asierta que no es vacio y se toma instantanea (#snap, tabla temporal + SQL dinamico unico: conteos de las 8 tablas, SUM ventas/ordenes/ubicacion, SUM Pedido.cantidad); luego se procesa P1 (6/3/1/21) y se asierta instantanea de P2 identica (EXCEPT en ambos sentidos). Lo mismo alrededor de sp_CopiarProyecto (P1 y P2 sin cambios) y sp_EliminarProyecto (P2 y P3 sin cambios).
- MINOR (c): tras la copia se comparan P3 vs P1: cifras de Articulo/Pedido/RowData/Parametros, sumas ventas/ordenes/ubicacion, y EXCEPT de valores de Articulo (codigo, descripcion, peso, ventas, ordenes, ubicacion) y de RowData; pedidos de P3 con articulo en P3.
- MINOR (a): anadido DPI.Tests\packages.config (MSTest.TestAdapter y MSTest.TestFramework 1.2.0, net45) e incluido en el csproj.
- MINOR (b): DPI.sln: sed -i solo inserto lineas; conserva el BOM UTF-8 y no hay ningun CR (ni en el sln ni en DPI.csproj, todo el repo usa LF). No hay copia original para comparar byte a byte; si el original era CRLF, no lo convirtio mi edicion (sed preserva CR existentes), pero no puedo demostrarlo. Las lineas anadidas usan LF, igual que el resto del fichero.
- (d) omitido.

Comandos y salida:
- `sqlcmd -S localhost -E -C -d DPI -b -i SQL\tests\test_aislamiento.sql` -> exit 1, "Mensaje 207 ... El nombre de columna 'idProyecto' no es valido" (rojo esperado; no toca datos).
- `MSBuild DPI.sln` sin errores; `vstest.console.exe DPI.Tests\bin\Debug\DPI.Tests.dll` -> Pruebas totales: 1, Correcto: 1.
- Nota: la parte verde del script (incluido #snap y SQL dinamico) no se puede ejecutar hasta las Tareas 2 y 3.

## Fix round 2 (esquema real)
- Literal de fecha `'2026-01-15'` -> `'20260115'` (independiente del idioma); no queda ningun literal de fecha con guiones (grep vacio).
- Comando: `sqlcmd -S localhost -E -C -d DPI -b -i SQL\tests\test_aislamiento.sql` (exit 1). Salida: 4 errores "El procedimiento TransfRowDataToPedidos / sp_ActualizarVentasYPedidos / sp_RelacionarProductos / sp_IndicadoresTop20 no tiene parametros y se han proporcionado argumentos" y despues `Mensaje 50001 ... P2 deberia tener 6 filas en Pedido tras TransfRowDataToPedidos` (linea 91).
- Conclusion: la preparacion de P1/P2 contra el esquema de la Tarea 2 (Proyecto, Parametros con PK idProyecto, Articulo, duplicado A1 rechazado por el indice unico, RowData, IndicadoresRelMixtas, ImportProgress) inserta bien; no hubo otros desajustes. Los unicos errores son los SP obsoletos (Tarea 3). Los datos reales no se tocan: al terminar el lote con error la conexion se cierra y se revierte la transaccion (verificado conteos de Proyecto/Articulo/RowData/Parametros sin filas de prueba).
