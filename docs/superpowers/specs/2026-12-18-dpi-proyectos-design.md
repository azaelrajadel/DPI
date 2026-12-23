# DPI por proyectos - diseno

Fecha: 2026-12-18. Estado: pendiente de aprobacion.
Codigo: `D:\DESARROLLO\DPI\DPI` (ASP.NET MVC 5, .NET 4.8, EF6 database-first, VS 2026).
Referencias (solo lectura): `D:\DESARROLLO\DiAlma` (modelo a seguir) y `D:\DESARROLLO\Dimodu`.

## 1. Intencion

DPI (posicionamiento de articulos en almacen con algoritmo genetico) hoy es monousuario y monoproyecto de hecho:
ninguna tabla tiene proyecto ni usuario, los procesos largos son singletons y los ficheros se comparten.
Dimensia quiere que DPI funcione como Dimodu y DiAlma: el usuario trabaja con **proyectos guardados en la base de
datos** (lista, nuevo, abrir, datos generales, copiar, eliminar) y cada pantalla opera sobre el proyecto abierto.
"Historial" significa, como en Dimodu y DiAlma, tener guardados los proyectos pasados; no hay versionado ni
instantaneas de resultados (ninguno de los dos programas lo tiene).

## 2. Objetivos / no objetivos / anti-objetivos

Objetivos
- Tabla `Proyecto` (las mismas columnas que Dimodu/DiAlma salvo `cerrado`) y todos los datos de DPI colgando de un proyecto.
- Cada usuario ve y abre los proyectos de su empresa; nadie puede tocar datos de un proyecto ajeno.
- Proyectos distintos pueden importar, actualizar y optimizar a la vez sin interferirse.
- Script SQL unico e idempotente, modelo EF (`DPI.edmx` y clases) actualizado, menu segun el avance del proyecto.

No objetivos
- **Cerrar / reabrir proyecto: no se implementa** (decision del usuario). La tabla `Proyecto` **no tiene columna `cerrado`** ni existe filtro de bloqueo.
- Versionado/historial de resultados, cambios en el algoritmo genetico, subir Bootstrap, nuevo diseno visual.
- Migrar los datos actuales: son de prueba y se descartan.

Anti-objetivos (seria un fallo aunque "funcione")
- Que un usuario vea/modifique datos de otra empresa. Que dos proyectos compartan estado en memoria o ficheros.
- Dejar procedimientos almacenados sin `@idProyecto` (un TRUNCATE global borraria todos los proyectos).

## 3. Restricciones

- Mantener patrones de Dimensia: `Session["idUsuario"|"idProyecto"|"proyecto"|"opMenu"]`, `ProjectActionResult`,
  `RepositorioGenerico` + `UnidadTrabajoDPI`, JS `DPI-project.js` al estilo `Dimodu-project.js`.
- BD `DPI` en SQL Server local (`localhost`, Windows auth disponible para el desarrollo). Scripts en `D:\DESARROLLO\DPI\SQL\`
  con nombre `AAAA-MM-DD_descripcion.sql`, idempotentes (`IF NOT EXISTS`), como los de DiAlma.
- `AspNetUsers.idEmpresa` existe en la BD `Usuarios` pero **no** en `DPI\Usuarios.edmx` ni `AspNetUsers.cs`: hay que añadirlo
  (y `Nombre`, `Apellidos`) para poder agrupar por empresa.
- `sp_ImportarRowDataDesdeCSV` lee el CSV con `BULK INSERT`/`OPENROWSET` desde SQL Server: la ruta debe ser visible para el
  servicio SQL. Por eso se mantiene una carpeta unica de importacion (`Content/Files`).
- Sin Python en la maquina; las herramientas son PowerShell/Bash, MSBuild de VS 2026 y `sqlcmd` (Windows auth).

## 4. Enfoques considerados

A. **Cambio completo de una vez, patron DiAlma (elegido).** `idProyecto` en todas las tablas y SPs, DAL/servicios por proyecto,
   modulo Proyecto completo. Es la unica forma consistente: con tablas globales a medias los usuarios se pisarian.
B. Por fases dejando la app operativa entre fases: descartado, los estados intermedios son incorrectos (datos compartidos).
C. Base de datos o esquema por proyecto: descartado, no es el patron de Dimensia y complica copiar/consultar.
Al ser descartables los datos actuales, la migracion puede vaciar tablas y crearlas limpias.

## 5. Diseno

### 5.1 Base de datos (script `SQL\2026-12-18_proyectos.sql`)
- `Proyecto(idProyecto int identity PK, nombre varchar(50) NOT NULL, cliente varchar(50) NOT NULL, elaborado, aprobado,
  fecha datetime, idUsuario nvarchar(128) NOT NULL)`. Longitudes y nulabilidad exactas: copiar de
  `D:\DESARROLLO\DiAlma\SQL\DiAlma_Create.sql` (~lineas 117-126).
- Vaciar `Articulo, Pedido, RowData, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20, Parametros, ImportProgress`
  (respetando FKs) y añadir `idProyecto int NOT NULL` con FK a `Proyecto` **ON DELETE CASCADE** a las 8 tablas.
- Claves: los `id` de `Articulo`/`Pedido` son identity global, asi que las PK de `Articulo, Pedido, RowData, CalcIncidenciaConjunta,
  IndicadoresRelMixtas, IndicadoresTop20` no cambian (los ids de articulo no se repiten entre proyectos). `Parametros` y
  `ImportProgress` pasan a **una fila por proyecto** (PK = `idProyecto`; en `Parametros` se retira la identidad de `id`/se
  sustituye por `idProyecto`). `Articulo`: indice unico `(idProyecto, codigo)`. Indices por `idProyecto` en las tablas grandes (`RowData`, `Pedido`).
- Vistas (`vArticulo`, `vRowData`, `vPedidos`): exponen `idProyecto`; `vPedidos` une `Articulo.idProyecto = RowData.idProyecto`.
  (Los nombres en el modelo EF son `qArticulo`/`qRowData`: se mantiene la correspondencia actual.)
- Procedimientos (todos reciben `@idProyecto int` y solo tocan sus filas; `TRUNCATE` -> `DELETE ... WHERE idProyecto`):
  `sp_ImportarRowDataDesdeCSV` (+ progreso por proyecto), `TransfRowDataToPedidos`, `sp_ActualizarVentasYPedidos`,
  `sp_RelacionarProductos`, `sp_IndicadoresTop20` (lee los `Parametros` del proyecto), `sp_ActualizarUbicaciones`,
  `sp_ActualizarDistanciaIndicadoresRelMixtas`.
- Nuevo `sp_CopiarProyecto(@idOrigen, @idDestino)`: copia maestro, pedidos/RowData, parametros y resultados con SQL por conjuntos,
  remapeando los ids de articulo (tabla de correspondencia via `MERGE ... OUTPUT`). Nombre del copiado: origen + "_copia" (max 50).

### 5.2 Modelo EF
- `DPI.edmx` (CSDL/SSDL/MSL) y las clases T4 (`Articulo.cs`, `Pedido.cs`, `RowData.cs`, `Parametros.cs`, `CalcIncidenciaConjunta.cs`,
  `IndicadoresRelMixtas.cs`, `IndicadoresTop20.cs`, `qArticulo.cs`, `qRowData.cs`, `Model1.Context.cs`): nueva entidad `Proyecto`, propiedad
  `idProyecto` y asociaciones. Se editan a mano; comprobacion: compila, el contexto arranca (valida metadatos) y en VS "Actualizar modelo
  desde la base de datos" no propone cambios. `Usuarios.edmx`/`AspNetUsers.cs`: añadir `idEmpresa`, `Nombre`, `Apellidos`.

### 5.3 Aplicacion
- `UsuariosDeLaEmpresa` (copia del de Dimodu, namespace de DPI, sin ProjectReference a Dimodu.Nucleo).
- `ProyectoController` `[Authorize]` (patron DiAlma, sin Cerrar/Reabrir): `Index` (proyectos de la empresa), `Nuevo`, `Cargar(id)`
  (fija `Session["idProyecto"|"proyecto"|"opMenu"]`), `DatosGenerales` GET/POST (el POST ignora el `idUsuario` del formulario),
  `Copiar`, `Eliminar` (limpia la sesion si era el activo). Todas comprueban `Pertenece(proyecto.idUsuario, idUsuario)`; un proyecto
  de otra empresa se trata como inexistente. Vistas `Views\Proyecto\Index` y `DatosGenerales`; `Scripts\DPI\DPI-project.js`.
  Se eliminan los restos muertos de `Views\Proyecto\*` antiguos, `_Layout_Default`, `Dimedonde.css/DimPasi.css`, `*.csproj.user` ajenos.
- Un `[ProyectoActivo]` (filtro) en `Articulo, RowData, Warehouse, Parametros` y la parte de datos de `DPI`: sin proyecto en sesion ->
  redirige a `Proyecto/Index`; con proyecto ajeno -> igual. El `idProyecto` **siempre** sale de la sesion validada, nunca de un parametro del cliente.
- DAL: `UnidadTrabajoDPI`/repositorios reciben el `idProyecto` y filtran siempre; `ExecuteStoreCommand`/SQL directo pasan `@idProyecto`.
- Procesos: `GeneticAlgorithmService`, `IS_Articulo`, `IS_RowData` y `ImportService` pasan de singleton unico a un **gestor por proyecto**
  (`ConcurrentDictionary<int, ...>`): un proceso a la vez por proyecto, varios proyectos en paralelo. Maximo de optimizaciones simultaneas
  del servidor: appSetting `DPI.MaxOptimizaciones` (por defecto 2); al llegar al limite se rechaza con mensaje "servidor ocupado, vuelva a
  intentarlo" (sin cola). [Llamada mia: el usuario no respondio al limite; es un valor configurable.] El estado de importacion sale de
  `ImportProgress` por proyecto.
- Ficheros: **carpeta unica `Content/Files`** (decision del usuario) pero con nombre unico por importacion
  (`<idProyecto>_<guid>_<nombreOriginal>`), borrado al terminar la importacion (exito o error, en `finally`). `Ubicaciones.xlsx` se genera en
  memoria/stream o con nombre unico y se borra tras servirlo; nunca nombre fijo.
- Menu (`opMenu` calculado en servidor desde la BD): 0 sin proyecto (solo "Mis proyectos"); 1 proyecto abierto (Datos iniciales,
  Parametros); 2 tablas del sistema actualizadas (Datos calculados, Algoritmo); 3 hay ubicaciones (Resultados). [Llamada mia, sobre los
  pasos del flujo actual: maestro/RowData -> Actualizar -> Parametros -> Ubicar -> Resultados.]
  `_Menu.cshtml` añade "Proyectos" y muestra el nombre del proyecto activo; reimportar el maestro invalida los calculados del proyecto.
- `Parametros`: al crear un proyecto se inserta su fila con los valores por defecto actuales.

## 6. Criterios de aceptacion
1. El script SQL se ejecuta dos veces seguidas sin error en una BD limpia y en la actual.
2. Dos usuarios de empresas distintas: cada uno solo ve sus proyectos; GET/POST directo a un id ajeno -> no encontrado, sin cambios.
3. Mismo usuario, dos proyectos: importar maestro+RowData, actualizar, optimizar en ambos a la vez; los resultados no se mezclan.
4. Copiar proyecto reproduce maestro, pedidos, parametros y resultados con ids de articulo remapeados.
5. Eliminar un proyecto borra todo su contenido (cascada) y limpia la sesion si era el activo.
6. Tras importar (correcto o con error) no quedan ficheros del proyecto en `Content/Files`.
7. `MSBuild` sin errores; sin llamadas SQL o consultas EF sin filtro de proyecto (revision por busqueda: `TRUNCATE`, `DELETE FROM`, repositorios).

## 6b. Decisiones tomadas tras la revision del diseno (llamadas mias, marcadas)

1. **Origen de los SP/vistas.** La BD local `DPI` es la copia autoritativa (leidos el 2026-12-18 con `sqlcmd -E`). Antes de modificarlos, el
   script guarda sus definiciones actuales en `SQL\DPI_definiciones_previas_2026-12-18.sql` (referencia, no se ejecuta).
2. **Valores por defecto de `Parametros`** (fila actual de la BD, que pasa a ser el valor inicial de cada proyecto nuevo):
   porVentas 0.40, porPedidos 0.60, porPeso 0.00, porCoincidencia 99.70, nroSimulaciones 1000000, nroIndividuos 1000, porAlmacen 100.00,
   valorRelFuerte 63, corrVentas 30, corrRelaciones 100, incluirSolInicial 1. Se centralizan en una sola constante/funcion (`ParametrosPorDefecto`).
3. **Niveles de menu y que se invalida.** Nivel 2 = existen filas de `CalcIncidenciaConjunta` del proyecto (se ejecuto "Actualizar").
   Nivel 3 = algun `Articulo` del proyecto con `ubicacion > 0` (el default actual es 0). Reimportar el **maestro** borra `Articulo` y, por
   dependencia, `Pedido`, `CalcIncidenciaConjunta`, `IndicadoresRelMixtas`, `IndicadoresTop20` de ese proyecto (comportamiento de hoy: `DELETE FROM Articulo`);
   conserva `RowData` y `Parametros`. Reimportar **RowData** reemplaza solo `RowData` del proyecto; los calculados se consideran obsoletos hasta volver a
   "Actualizar" (se borran `Pedido`/`CalcIncidenciaConjunta`/indicadores del proyecto para que el menu vuelva al nivel 1).
4. **Importacion con `idProyecto`.** `sp_ImportarRowDataDesdeCSV` ya carga en una tabla temporal `#TempData` (local a la sesion), asi que no hay
   colision entre importaciones concurrentes; solo cambia el `INSERT INTO RowData` para añadir `@idProyecto`, y `DELETE ... WHERE idProyecto` en
   lugar de `TRUNCATE`. `IS_Articulo` (`SqlBulkCopy` + `DELETE FROM Articulo`) y `clsIndicadores` (`TRUNCATE TABLE IndicadoresRelMixtas`) entran en
   el alcance: el `idProyecto` se añade a las columnas mapeadas y los borrados se acotan. El progreso va en `ImportProgress` (una fila por proyecto).
5. **Operaciones sobre un proyecto con un proceso en marcha.** Eliminar, copiar o reimportar un proyecto con importacion/actualizacion/optimizacion activa
   se **rechaza con mensaje** ("el proyecto tiene un proceso en curso"). El estado en memoria (progreso/resultado del algoritmo) se pierde al reciclar el
   pool, como hoy; lo persistente (ubicaciones) ya se escribe en BD al terminar o pausar.
6. **Empresa.** Misma logica que Dimodu: si el usuario no tiene `idEmpresa` (o no se puede saber) solo ve sus propios proyectos. No hay rol de
   administrador global; si se necesitara mas adelante, es una ampliacion aparte.
7. **Cascadas.** SQL Server rechaza varias rutas en cascada. Regla: FK `ON DELETE CASCADE` desde `Proyecto` solo a `Articulo`, `RowData`, `Parametros` e
   `ImportProgress`; `Pedido`, `CalcIncidenciaConjunta`, `IndicadoresRelMixtas` e `IndicadoresTop20` llevan `idProyecto` (para filtrar) con FK sin cascada, y la
   accion Eliminar los borra explicitamente, en orden y en una transaccion, antes de `Proyecto`. El criterio de aceptacion 5 no cambia.
8. Codigos de articulo duplicados dentro de un proyecto: la importacion falla con mensaje claro (indice unico `(idProyecto, codigo)`).

## 7. Queda para quien construya
Longitudes exactas de columnas, texto de los mensajes, estilo de las vistas (copiar el de DiAlma), orden de las migraciones del edmx,
tests de aislamiento entre proyectos, y la reescritura detallada de cada SP respetando su logica actual.
