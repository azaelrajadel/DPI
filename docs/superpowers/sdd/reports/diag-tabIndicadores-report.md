# Diagnóstico: «Error al ejecutar la tarea: tabIndicadores» (paso 4 de Actualizar)

Fecha: 2026-12-23. Proyecto web `D:\DESARROLLO\DPI\DPI`, BD local `DPI`.

## 1. Estado inicial del proyecto 1061 (antes de tocarlo)

Proyecto 1061 «Proyecto 1» / «Cliente 1» (usuario 3433e634-…, creado 2026-12-20 14:27). Consultado en solo lectura
antes de cualquier cambio:

| Tabla | Filas |
|---|---:|
| Articulo | 800 (los 800 tienen ventas>0 y ordenes>0; 2 con descripción de más de 50 caracteres) |
| RowData | 1.000.000 |
| Pedido | 986.890 |
| CalcIncidenciaConjunta | 224.015 |
| IndicadoresRelMixtas | **0** |
| IndicadoresTop20 | 160 |

Parametros: porVentas 0,40 · porPedidos 0,60 · porPeso 0,00 · porCoincidencia 99,70 · nroSimulaciones 1.000.000 ·
nroIndividuos 1.000 · porAlmacen 100,00 · **valorRelFuerte 63** · corrVentas 30 · corrRelaciones 100 ·
incluirSolInicial 1 (los valores por defecto).

Es decir: el usuario tenía Maestro_01 + RowData_01, los pasos 1-3 hechos y el paso 4 a medias (Top20 guardado,
relaciones mixtas borradas y sin volver a guardar, valorRelFuerte sin recalcular).

## 2. Reproducción y excepción real

Prueba temporal (`DPI.Tests\DiagReproTemporal.cs`, ya eliminada; copia en el scratchpad) que importa por el mismo
camino que la aplicación (`IS_Articulo.Para(id).StartImport(bytes)`, `IS_RowData.Para(id).StartImport(ruta)`) en
proyectos `__diag__`, ejecuta los 4 pasos en el orden de la página (TransfRowDataToPedidos, sp_ActualizarVentasYPedidos,
sp_RelacionarProductos, `Indicadores.ActIndicadorTop20()` + `ActIndicadorRelMixta()`) dos veces seguidas y registra la
excepción completa. Además, el paso 4 sobre el proyecto 1061 directamente (autorizado por el usuario).

| Datos | Paso 4 (antes del arreglo) |
|---|---|
| Proyecto 1061 (Maestro_01 + RowData_01) | **FALLA** (Top20 OK; relaciones mixtas no) |
| `__diag__` Maestro_01 + RowData_01 (1.000.000) | **FALLA** igual (y al reintentar) |
| `__diag__` Maestro_01 + RowData_02 (2.000) | OK |
| `__diag__` Maestro_01 + RowData_03 (20.000) | **FALLA** en `sp_IndicadoresTop20` (y al reintentar) |
| `__diag__` Maestro_01 + RowData_04 / RowData_05 | OK |

Excepción con RowData_01 / proyecto 1061 (tras ~16 s):

```
System.Data.Entity.Validation.DbEntityValidationException: Validation failed for one or more entities.
See 'EntityValidationErrors' property for more details.
   VAL IndicadoresRelMixtas.descripcionB: El campo descripcionB debe ser un tipo de cadena o matriz con una longitud máxima de '50'.
   VAL IndicadoresRelMixtas.descripcionB: (2 entidades)
   en System.Data.Entity.Internal.InternalContext.SaveChanges()
   en DPI.DAL.Repositorios.UnidadTrabajoDPI.Save() en UnidadTrabajoDPI.cs:línea 203
   en DPI.Models.Clases.Indicadores.ActIndicadorRelMixta(Parametros param) en clsIndicadores.cs:línea 87
   en DPI.Models.Clases.Indicadores.ActIndicadorRelMixta() en clsIndicadores.cs:línea 54
```

Excepción con RowData_03 (inmediata):

```
System.Data.SqlClient.SqlException (0x80131904): Los datos de cadena o binarios se truncarían.
Error Number:8152, State:30, Class:16   (en EXEC dbo.sp_IndicadoresTop20)
```

El mensaje que devolvía el servidor era ese `ex.Message` («Validation failed for one or more entities…»), pero la vista
solo mostraba «Error al ejecutar la tarea: tabIndicadores».

## 3. Causa raíz

`Articulo.descripcion` es `varchar(100)` (y el maestro admite hasta 100 caracteres), pero las tablas del paso 4
copian esa descripción en columnas `varchar(50)`: `IndicadoresTop20.descripcion` e
`IndicadoresRelMixtas.descripcionA/B` (también `MaxLength=50` en el modelo EF `DPI.edmx`).

- Relaciones mixtas: con RowData_01, `REF-ESPECIAL-20CHARS` (descripción de 53 caracteres, puesto 179 del ranking,
  justo fuera del top 160) tiene relaciones fuertes con artículos del top → 2 relaciones mixtas con `descripcionB` de 53
  caracteres → la validación de EF rechaza el `SaveChanges`.
- Top 20: con RowData_03, un artículo de descripción larga entra en el top 20 % → `INSERT … SELECT` de
  `sp_IndicadoresTop20` falla con el error 8152.

Además, `ActIndicadorRelMixta` borraba las relaciones anteriores en otra conexión **antes** de guardar, así que cada
fallo dejaba el proyecto sin relaciones mixtas (el estado observado en 1061).

## 4. Hipótesis comprobadas

| Hipótesis | Resultado | Evidencia |
|---|---|---|
| Truncamiento de descripciones (varchar(50) frente a 100) | **CONFIRMADA** | Excepciones de arriba; RED de las pruebas nuevas; con el esquema/modelo a 100 todo pasa |
| Tiempo de espera de comando (30 s) | Descartada | Todos los SP del controlador usan `CommandTimeout = 0`; el paso 4 completo tarda 15-18 s con 1M líneas (Top20 0,1-0,2 s); el fallo con RowData_03 es inmediato (0,1 s) |
| Memoria/tiempo del analizador con 1M líneas | Descartada | Con el arreglo termina en ~17 s y 217 relaciones mixtas |
| `Parametros` sin fila / división por cero | Descartada | 1061 y los `__diag__` tienen fila; sin fila el paso ya lanzaba «El proyecto no tiene parámetros.» (cubierto en prueba) |
| Artículos sin ventas / listas vacías (`ElementAt`, `Max`) | Descartada | 800/800 con ventas; `ValorRelacionFuerte` ya protege la lista vacía |
| `valorRelFuerte` fuera de rango | Descartada | Se guarda 478 (int) sin error |
| `Db.Save()` rechazando por proyecto (Modified/Deleted) | Descartada | Pila: el fallo es la validación de EF (`DbEntityValidationException`), no `EntidadDeOtroProyecto` |
| FK no confiables | Descartada | `sys.foreign_keys WHERE is_not_trusted=1` vacío antes y después |

## 5. Cambios

- `SQL\2026-12-24_descripciones_indicadores.sql` (nuevo, idempotente, transaccional, no destructivo): ensancha
  `IndicadoresTop20.descripcion` e `IndicadoresRelMixtas.descripcionA/B` a `varchar(100)` conservando `NOT NULL` y la
  collation; comprobación final. Registrado en `SQL\LEEME_despliegue_proyectos.md` (punto 5c). Sin índices, vistas ni
  SP con variables que dependan de la longitud (revisados `sp_CopiarProyecto`, `sp_EliminarProyecto`,
  `sp_ActualizarUbicaciones`, `sp_ActualizarDistanciaIndicadoresRelMixtas`).
- `DPI\DPI.edmx`: `MaxLength` 50 → 100 en esas tres propiedades (SSDL y CSDL); las clases generadas no cambian
  (string sin atributos).
- `DPI\Models\Clases\clsIndicadores.cs`: `ActIndicadorRelMixta` hace borrar + insertar + `valorRelFuerte` en **una
  transacción** de la unidad (`Db.Context.Database.BeginTransaction()`; el `DELETE` va por esa conexión). Si algo
  falla se deshace todo y el proyecto conserva sus relaciones anteriores (antes quedaban borradas).
- `DPI\Controllers\WarehouseController.cs`: los 4 pasos responden con `ErrorDeTarea(tarea, ex)`: `Trace.TraceError` del
  detalle (tarea + excepción completa) y al navegador `{ success = false, message = MensajeErrorTarea }`:
  «No se ha podido completar la tarea. Vuelva a pulsar «Iniciar Actualización» para repetir la actualización; si el
  error se repite, consulte con el administrador.» (sin pila, rutas ni SQL).
- `DPI\Views\Warehouse\Actualizar.cshtml`: cada tarea tiene `nombre`; en las dos ramas de error la celda muestra un
  aspa roja y `showAlert('error', 'Actualización de Tablas', escaparHtml(mensajeErrorTarea(task, …)), 'Aceptar')`, con
  el texto «Error en la tarea «Actualizar Indicadores»: <mensaje del servidor>» (`data.message`, o `ActionMessage` del
  filtro de proyecto activo; si no hay respuesta, un texto genérico). Sin `showMessage`.
- Pruebas: `DPI.Tests\IndicadoresTests.cs` (nuevo, 11 pruebas) y `CorreccionesMenoresTests.Actualizar_TareaConError_HabilitaElBoton`
  adaptada al nuevo texto.

Recuperación para el usuario: tras un fallo basta con volver a pulsar «Iniciar Actualización» (los 4 pasos son
idempotentes y el paso 4 ya no deja el proyecto a medias). Con el arreglo desplegado (script SQL + web) el fallo no se
reproduce con ninguno de los ficheros.

## 6. TDD

RED (código y esquema originales, con stubs `NotImplementedException` para los helpers nuevos) de las 11 nuevas + la adaptada: 12 pruebas, 2 correctas (`Desc100_TieneCienCaracteres` y la adaptada, aún sin adaptar),
10 con error:

- `Modelo_DescripcionesDeIndicadores_Longitud100`: «Se esperaba <100>, pero es <50>. CSpace descripcionA».
- `BD_DescripcionesDeIndicadores_Varchar100NotNull`: elemento 0 no coincide (varchar(50)).
- `ActIndicadorTop20_DescripcionDe100EnElTop_SeGuardaCompleta`: `SqlException: Los datos de cadena o binarios se truncarían.`
- `ActIndicadorRelMixta_DescripcionDe100_SeGuardaCompleta`: `DbEntityValidationException`.
- `ActIndicadorRelMixta_SiFallaElGuardado_ConservaLasRelacionesAnteriores`: número diferente de elementos (la relación anterior se había borrado).
- `Actualizar_LosCuatroPasos_DosVecesSeguidas_Exito`: «vez 1: Validation failed for one or more entities…».
- `ActualizarIndicadores_ConError_MensajeLegibleSinDetalleInterno`, `MensajeErrorTarea_…`: `NotImplementedException`.
- `Actualizar_LasCuatroAccionesUsanElMensajeLegible`: la fuente no contiene `ErrorDeTarea`.
- `Actualizar_Vista_MuestraElMensajeDelServidor`: «Se esperaba <2>, pero es <0>».

GREEN (tras script SQL + cambios): `vstest /Tests:IndicadoresTests,Actualizar_TareaConError_HabilitaElBoton` →
**12/12 correctas** (35 s).

Escenarios reales tras el arreglo (prueba temporal, dos veces seguidas cada uno): RowData_02, 03, 04, 05 y 01 → los 4
pasos OK las dos veces (RowData_01: paso 1 54-108 s, paso 2 ~9 s, paso 3 ~17 s, paso 4 ~17 s).

## 7. Flujo posterior (punto 5)

Sobre un `__diag__` con Maestro_01 + RowData_01, por los controladores (`WarehouseController` con sesión simulada):

- 4 pasos ×2: todos `success=True`; el paso 1 informa `descartadas=9944` (lo esperado según `DatosPrueba\LEEME.md`).
- Tras Actualizar: Pedido 986.890, CalcIncidenciaConjunta 224.015, RelMixtas 217 (2 con descripción de 53), Top20 160,
  valorRelFuerte 478; **nivel de menú = 2**.
- `ParametrosController.Guardar(ParametrosPorDefecto)` → `Success=True` («Se han actualizado los Parámetros del
  Sistema.»). Nota: Guardar también ejecuta `ActIndicadorRelMixta`, así que antes del arreglo también fallaba con estos
  datos.
- `Ubicar`: modelo = 800 artículos con ventas y órdenes. `OptimizeWarehouse` → «Se ha iniciado el algoritmo»; a los 2 s
  «En progreso», generación 2; `DetenerOptimizacion` → `success=True`. (Por diseño, detener guarda la mejor solución
  hasta ese momento: 800 ubicados; el proyecto `__diag__` se borró después.) El modelo de `Ubicaciones` se construye sin
  error (en la prueba solo falló `Url.Content` por no tener `RequestContext` el contexto simulado).

## 8. Estado final del proyecto 1061

Se ejecutaron sobre 1061, con el arreglo, los 4 pasos por el controlador dos veces seguidas (todo `success=True`) y
`ParametrosController.Guardar` con los valores por defecto (iguales a los que ya tenía). Queda:

- Maestro_01 (800 artículos) + RowData_01 (1.000.000 líneas), sin cambios de nombre ni datos generales.
- Pedido 986.890 · CalcIncidenciaConjunta 224.015 · **IndicadoresRelMixtas 217** · IndicadoresTop20 160 · 800 artículos
  con ventas · 0 ubicados.
- Parametros: los mismos valores por defecto salvo **valorRelFuerte = 478** (recalculado por el paso 4; antes 63).
- Nivel de menú 2: listo para *Parámetros* y *Algoritmo* (Ubicar) en la pantalla.

## 9. Verificación

- `MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m` → sin errores.
- vstest completo (`DPI.Tests.dll`, ya sin la prueba temporal): **Pruebas totales: 262, Correcto: 262** (251 previas + 11
  nuevas; 9,3 min).
- BD al final: solo el proyecto 1061 (ningún `__diag__`); 0 filas de otros proyectos en Articulo, RowData, Pedido,
  CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20 y Parametros; 1061 con los conteos del punto 8
  (comprobado después de la suite: Articulo 800, RowData 1.000.000, Pedido 986.890, Calc 224.015, RelMixtas 217,
  Top20 160, valorRelFuerte 478).
- `aspnet_compiler -v /temp -p <copia sin obj, _bak_accesos, Content\Files, *.edmx>` → exit 0; control con error
  inyectado en la copia de `Warehouse\Actualizar.cshtml` → `CS0029` en Actualizar.cshtml(164), exit 1. (La copia del
  scratchpad no se pudo borrar: VBCSCompiler retiene `bin\roslyn`.)
- `sqlcmd -S localhost -E -C -d DPI -b -i SQL\2026-12-24_descripciones_indicadores.sql` dos veces → exit 0 las dos
  (1.ª: 3 columnas ensanchadas; 2.ª: «sin cambios»). `is_not_trusted=1` → vacío.
- Finales de línea/BOM conservados (contados con `tr -cd '\r' | wc -c` y PowerShell): `clsIndicadores.cs` 94/94 líneas
  CRLF con BOM; `WarehouseController.cs` 3 CR como antes, BOM; `Actualizar.cshtml` CRLF (163/163) con BOM; `DPI.edmx`
  CRLF (806) con BOM; `DPI.Tests.csproj` LF (1 CR suelto preexistente) con BOM; `IndicadoresTests.cs` LF con BOM (como
  las demás pruebas); `LEEME_despliegue_proyectos.md` LF.
- Nota del proceso: en la primera reproducción con RowData_01, el borrado del `__diag__` en el `finally` de la prueba
  temporal agotó los 30 s por defecto de EF (`sp_EliminarProyecto` de 1M líneas) y quedó el proyecto 5745; se borró a
  mano con `sqlcmd … EXEC dbo.sp_EliminarProyecto 5745` y la prueba temporal pasó a usar `CommandTimeout = 0`
  (la aplicación usa 300 s en `ProyectoController`).
- Nota del proceso: un primer intento de editar el `.edmx` y el `.csproj` con `sed` de Git Bash quitó los CR; se
  detectó con el recuento y ambos se rehicieron desde la copia original con PowerShell.

## 10. Preocupaciones / fuera de alcance

- `ParametrosController.Guardar` sigue devolviendo `"Ocurrió un error. " + e.Message` (texto técnico) si falla; no se
  ha tocado (no es de la pantalla Actualizar).
- `WarehouseController.Ubicaciones` usa `Max/Min/Average` sobre las relaciones mixtas: con 0 relaciones (p. ej. un
  proyecto con el paso 4 fallido antes de este arreglo y luego Ubicar) lanzaría; no se ha tocado.
- El analizador de relaciones lee con EF (tiempo de espera por defecto 30 s); con 1M líneas sus consultas caben de
  sobra (paso 4 completo ~17 s), pero con datos mucho mayores podría acercarse.
- El nivel de menú 2 se alcanza con solo tener CalcIncidenciaConjunta (paso 3), aunque falle el paso 4.
- El despliegue necesita el script SQL **y** la web nueva juntos (el modelo EF espera 100).
