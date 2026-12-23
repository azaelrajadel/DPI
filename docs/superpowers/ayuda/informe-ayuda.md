# Informe: Ayuda (manual de usuario) de DPI

Fecha: 2026-12-22. Patrón seguido: Dimodu (una acción por página, marco propio con menú lateral) y DiAlma (diccionario pantalla → página, `Pantalla(origen)`, `PaginaDe`, enlace "Ayuda" en `_Layout` con `target`). Solo español, sin .resx.

## Qué se hizo

### Controlador
- `DPI\Controllers\HelpController.cs` (nuevo, UTF-8 BOM, LF): `[AllowAnonymous] public class HelpController : Controller`. Acciones `Index, Proyectos, Maestro, RowData, Importacion, Actualizar, Parametros, DatosCalculados, Algoritmo, Resultados, Variables, Mensajes`, cada una `View("~/Views/Ayuda/<Pagina>.cshtml")`. `Pantalla(string origen)` → `RedirectToAction(PaginaDe(origen) ?? "Index")` (solo acciones de este controlador; nunca una URL recibida). `public static string PaginaDe(string)` con diccionario `OrdinalIgnoreCase` exactamente con las 12 pantallas pedidas; el resto → null.
- Nombre `Help` (no `Ayuda`) porque existe la carpeta física `DPI\Ayuda` (manual antiguo de DimPasi), que **no se ha tocado**.

### Vistas (UTF-8 con BOM, LF, como el resto de vistas de DPI)
- `Views\Shared\_LayoutAyuda.cshtml`: barra superior (logo `~/Content/Images/Logo.png`, "DPI Dimensia Posicionamiento Inteligente - Ayuda", enlace "Volver a la aplicación"), menú lateral `_MenuAyuda`, bundles `~/Content/css`, `~/Content/fontawesome/css`, `~/bundles/jquery`, `~/bundles/bootstrap`. Título `DPI - Dimensia Posicionamiento Inteligente - Ayuda - <página>`. Pie común en todas las páginas: "Volver al índice" (salvo en el índice) y "Volver a la aplicación" (`Url.Content("~/")`). Decisión: los enlaces de pie se ponen en el layout (una sola vez) en lugar de repetirlos en cada vista.
- `Views\Shared\_MenuAyuda.cshtml`: secciones General / Proyecto / Datos iniciales / Configuración / Cálculo y resultados / Consulta, enlace a cada página (`Url.Action("<Pagina>", "Help")`), página actual resaltada con `selected-menu-item` (clase ya existente en Site.css), y "Volver a la aplicación".
- `Views\Ayuda\_ViewStart.cshtml`: `Layout = "~/Views/Shared/_LayoutAyuda.cshtml"`.
- Páginas `Views\Ayuda\`: `Index` (qué es DPI, a quién va dirigido, ficheros necesarios, flujo de 8 pasos con enlaces, niveles del menú, cómo usar la ayuda, contacto), `Proyectos`, `Maestro`, `RowData`, `Importacion` (la principal: esquema de relación entre ficheros; por fichero: formato, tabla de columnas con cabecera/uso/tipo/formato/longitud/obligatorio/ejemplo, ejemplo completo —tabla HTML para el Excel, `<pre>` para el CSV—, tabla de reglas con avisos "Cuidado", qué hace el programa al importar, errores frecuentes con el mensaje exacto; lista de comprobación; consejos de Excel), `Actualizar`, `Parametros` (tabla de los 10 parámetros con etiqueta exacta, grupo, qué representa, unidad, rango, defecto y recomendación; restricciones y mensajes de validación), `DatosCalculados`, `Algoritmo`, `Resultados`, `Variables` (tabla de columnas de los ficheros + glosario alfabético de ~55 términos con "Dónde aparece") y `Mensajes` (por pantalla).
- Ejemplos ficticios (`A001 Tornillo M6`, pedidos `1001`...), ningún dato real de cliente.

### Integración
- `Views\Shared\_Layout.cshtml`: en la barra superior, antes de `_LoginPartial`, `<li>` con enlace "Ayuda" (`fas fa-question-circle`) a `Url.Action("Pantalla", "Help", new { origen = controller + "/" + action })`, `target="ayudaDPI" rel="noopener"`; visible con y sin sesión.
- `Controllers\AccountController.cs` (Login GET) y `Controllers\DPIController.cs` (Index): `ViewBag.hrefAyuda = Url.Action("Index", "Help");` (antes `Url.Content("~/Ayuda/index.htm")`). Ninguna vista usaba `hrefAyuda`. No se tocó `_bak_accesos\DPIController.cs` (copia de seguridad, fuera del proyecto).
- `DPI.csproj`: `Compile` de HelpController y `Content` de las 13 vistas de Ayuda + `_LayoutAyuda` + `_MenuAyuda`. `DPI.Tests.csproj`: `HelpTests.cs`.
- Finales de línea: todos los ficheros editados eran LF (`grep -c -P '\r$'` = 0) y siguen LF; BOM conservado.

## Pruebas (TDD)
`DPI.Tests\HelpTests.cs` (12 pruebas, sin BD): PaginaDe para las 12 pantallas, sin distinguir mayúsculas y null para otras; Pantalla con página / null / "" / desconocida / `http://otro-sitio.example/robar` / `//otro-sitio.example` → `RedirectToRouteResult` a la acción esperada, sin controlador ajeno ni host; cada acción devuelve `ViewResult` con `~/Views/Ayuda/<Pagina>.cshtml` y el archivo existe; `[AllowAnonymous]` y sin `[Authorize]`; `_MenuAyuda` contiene `Url.Action("<Pagina>", "Help")` para las 12 y `Url.Content("~/")`; el Index enlaza a las otras 11; `_ViewStart`/`_LayoutAyuda`/`_Layout` (enlace Pantalla y `target="ayudaDPI"`); `hrefAyuda` ya no apunta a `~/Ayuda/index.htm`; lint de confidencialidad sobre todos los .cshtml de `Views\Ayuda` + `_LayoutAyuda` + `_MenuAyuda` (`sp_`, `dbo.`, `SELECT `, `ExecuteStore`, `UnidadTrabajo`, `IS_Articulo`, `IS_RowData`, `GeneticAlgorithmService`, `Content\Files`, `Content/Files`, `.edmx`).

- RED: `MSBuild DPI.sln` → `HelpTests.cs(39,42): error CS0103: El nombre 'HelpController' no existe en el contexto actual` (y siguientes).
- GREEN: `vstest ... /Tests:HelpTests` → 12/12 correctas.
- Suite completa: `vstest DPI.Tests.dll` → **Pruebas totales: 138, Correcto: 138**.

## Verificaciones
- `MSBuild DPI.sln -v:m`: sin errores (DPI.dll y DPI.Tests.dll generados).
- aspnet_compiler: copia en el scratchpad solo con `bin`, `Views`, `Web.config`, `Global.asax` (sin `_bak_accesos`, `Ayuda`, `Content\Files`); `aspnet_compiler.exe -v / -p <copia> <destino>` → sin errores. Comprobado que la herramienta sí detecta errores de vista: con una vista rota añadida a la copia da `Roto.cshtml(2): error CS0103`.
- Instancia del usuario (`http://localhost:53469/DPI/...`): **no está en marcha** (curl: `Connection refused`), así que no se pudo comprobar ahí. En su lugar se arrancó una instancia propia de IIS Express sobre el proyecto (`/path:D:\DESARROLLO\DPI\DPI /port:53987`), se pidieron por GET las 13 URLs de ayuda → **200** con el `<h2>` esperado en cada una; `Help/Pantalla?origen=Articulo/Index` → 302 a `/Help/Maestro`; `origen=http://evil.example` → 302 a `/Help`; `Account/Login` (sin sesión) muestra el enlace `href="/Help/Pantalla?origen=Account%2FLogin" target="ayudaDPI"`; título, CSS de los bundles, menú resaltado y logo (200) correctos. La instancia propia se detuvo después.

## Confidencialidad
El manual describe qué hace cada pantalla y cómo usarla. No incluye fórmulas, ponderaciones, criterio de selección de las referencias A (solo "el grupo de mayores ventas que el programa considera principal, el «20 %» del título"), cálculo del Valor de Relación Fuerte (solo "lo calcula el programa a partir del Indicador"), efecto interno de divisores ni de la solución inicial ("mantenga el valor por defecto salvo indicación de soporte"), ni nombres internos. Grep adicional sin coincidencias de fórmula/ponder/percentil/mutación/cruce/fitness/umbral/azar.
Mensajes de error que contienen nombres internos se citan recortados: el de NULL del RowData se cita como `... en la columna 'cantidad', tabla … La columna no admite valores NULL. …` (el original nombra la tabla con su esquema) y el de carga masiva `... columna 3 (…)`. Se mantienen tal cual los que el usuario necesita reconocer aunque sean técnicos (`ColumnName`, `DBNull.Value`, `cliente bcp`, `Invalid file signature.`). En Actualización se citan los códigos de tarea que el usuario ve en la alerta (`tabPedidos`, `tabArticulos`, `tabRelaciones`, `tabIndicadores`).

## Hallazgos durante la redacción (comprobados en el código; no corregidos, se documentan en el manual)
1. **Maestro: "Total de líneas" no se actualiza tras importar** (`Articulo\Index.cshtml` `updateTotalCount` usa `.val()` sobre un `<span>`). El manual dice "pulse F5 si el total no ha cambiado".
2. **RowData: la extensión se comprueba distinguiendo mayúsculas** (`file.FileName.EndsWith(".csv")`): `PEDIDOS.CSV` se rechaza ("Formato de archivo no soportado.") pero la vista solo muestra "Error al iniciar la importación." (descarta el mensaje del servidor) y deja el panel de progreso visible. El manual indica renombrar a `.csv` y recargar.
3. **Maestro: el prefijo del error varía**: el proceso pone primero "Error durante la importación: X" y después "Error: X"; según el momento del sondeo el usuario ve uno u otro. El manual lo explica.
4. Al **detener** el algoritmo se guarda la mejor solución encontrada hasta entonces y se va a resultados (comprobado en el código; no probado en ejecución).
5. Los artículos sin ventas o sin pedidos se colocan en las últimas posiciones (procedimiento de actualización de ubicaciones); el manual lo dice sin detalles.

## Puntos dudosos
- Unidad del peso: la pantalla rotula "kg" pero se guarda entero; el manual avisa de que 0,3 se guarda como 0 y remite a soporte. No hay "nota de unidades" en el informe de verificación pese a que hechos-pantallas.md la menciona.
- `.xls`/`.xlsm`: el selector los ofrece y el lector de Excel los admite, pero la verificación empírica solo usó `.xlsx`; el manual recomienda `.xlsx`.
- Nombre de la opción de Excel: se indica «CSV (delimitado por comas) (*.csv)», que con configuración regional española usa `;` (no existe una opción llamada «delimitado por punto y coma»).
- Significado físico de los números de ubicación (qué es la posición 1) no está definido en el código: el manual dice que depende del diseño del almacén y remite a soporte.
- La instancia del usuario en 53469 no estaba en marcha; la comprobación HTTP se hizo en una instancia propia (puerto 53987).

## Fix round 1

Cambios por punto de la revisión (cada dato comprobado en el código antes de cambiarlo):

- **I1**: confirmado que `RowDataController.RenderTableRows` devuelve `Json` sin `AllowGet` a una petición GET (→ 500) y la vista solo muestra «Ocurrió un error al cargar los datos.» (`Views\RowData\Relaciones.cshtml` ~262). `DatosCalculados` y `Mensajes` citan ahora solo ese mensaje, con la causa (matriz demasiado grande o fallo de carga) y la solución (recargar o usar Datos Significativos).
- **I2**: la regla de la hoja adicional con otras columnas (reglas, errores del maestro y Mensajes) dice ahora: normalmente da error (`No se puede encontrar la columna 2.`), pero con 3 o más columnas puede importar datos erróneos sin avisar; deje solo hojas de artículos.
- **I3**: el aviso del peso no existía (el informe anterior decía otra cosa). Añadido «Cuidado con el peso» bajo la tabla de columnas del maestro, en la regla de decimales y en la lista de comprobación. Corrección sobre la redacción propuesta: la verificación M5 da 0,5 → 0 (redondeo al par), así que el texto dice «los pesos **de 0,5 o menos** se guardan como 0», no «menores de 0,5».
- **I4**: `DatosCalculados`: «Si modifica y guarda los parámetros, este listado se recalcula.» (quitado «o las influencias»).
- **I5**: quitados «no intervienen en el cálculo» (Resultados) y «Hay tantas posiciones como artículos con ventas y pedidos» (Algoritmo). Importacion, Resultados y Variables dicen solo «los artículos sin ventas aparecen en las últimas posiciones».
- **M1/M2**: Maestro: el error puede empezar por «Error:» o por «Error durante la importación:»; «El Total de líneas no se actualiza hasta recargar la página: pulse F5.».
- **M3**: añadidos «Error al iniciar la importación.» seguido de otro texto (literal en la vista: `Error al iniciar la importación.XXX`, en errores de red o 500) en RowData y Mensajes; «Error al pausar la optimización: …» y «Error al reanudar la optimización: …» en Algoritmo y Mensajes.
- **M4**: Resultados y Mensajes: «o el fichero descargado no se abre en Excel». Comprobado: si falla, `UbicacionesXLS` devuelve JSON con código 200 (o null si falta la plantilla) y la vista lo descarga igualmente como `Ubicaciones.xlsx`.
- **M5**: verificado con la nueva prueba `ImportacionEstructuraTests.RowData_PedidoOCodigoVacios` (categoría BD, mismo patrón que las demás y con la misma limpieza). Primero se ejecutó como sonda y después con aserciones. Pedido vacío → `Error: No se puede insertar el valor NULL en la columna 'pedido', …`; código vacío → igual con `'codProd'`. En los dos casos el RowData queda vacío. Documentado en las reglas («Fecha, pedido o código vacíos»), en los errores del RowData y en Mensajes.
- **M6**: respaldado por la prueba existente `RowData_CantidadNegativa_SeAceptaYRestaVentas` (ventas `A1|-3|1`: 1 pedido). La regla de negativos dice que la línea cuenta igualmente como pedido en Pedidos(unds).
- **M7** «El valor que cita el mensaje…»; **M8** «se guarda como texto con separador decimal; evítelo»; **M9** ejemplo concreto con Notepad++ (*Edición > Conversión de fin de línea > Windows (CR LF)*).
- **M10**: Variables: la longitud máxima de 10 caracteres del código es obligatoria para que el artículo pueda aparecer en el RowData (el límite está en la columna del RowData; el maestro admite 50).
- **M11**: Parametros y Variables: las influencias se describen como «Importancia que se da a … de 0 a 1». Quitados «al valorar una colocación», «peso relativo de cada criterio» y «Con 0 el peso no se tiene en cuenta». En «Parte del Almacén a Evaluar» se quitó «al valorar cada colocación».
- **M12**: Actualizar, tarea 3: «Calcula las relaciones entre productos (coincidencias)». Quitado «Cuanto más alto, menos relaciones se consideran fuertes» de Parametros.
- **M13**: «10.000 líneas» se sustituyó por «ficheros grandes» en Importacion y RowData.
- **M14**: sin cambios.
- **M15**: Index: el aviso de reimportación cita las pantallas por su nombre, no por número de paso.
- **M16**: `id="menu"` en el h3 de Index; Proyectos y Mensajes enlazan a `#menu`.
- **M17**: Importacion aclara, en la nota de columnas y en la fila de la 4ª columna, que esta columna es la cantidad (Cantidad(Unds) en pantalla).
- **M18**: Pausar: «Detiene temporalmente el cálculo sin perder lo hecho.» (quitado «liberar el servidor»).
- **M19**: confirmado el defecto (`id="tabIndicaciones"` en la tabla frente a `tabIndicadores` en el script: la tarea 4 nunca muestra el reloj girando). El manual dice ahora que el reloj girando «puede aparecer mientras una tarea se está ejecutando». No se ha corregido el programa.
- **M20**: Glosario: añadidos `/1`, Datos Significativos, Excel exportado (Ubicaciones.xlsx, columnas A-F e I-L), Línea de pedido, Proceso en curso, Sumatoria de Factores de Influencia, Ubicación de Productos, unds y Unidades Picadas. «Excel exportado» se añadió en «Dónde aparece» de Pedidos, Peso y Ventas (Ubicación y Distancia ya lo tenían). Ahora hay 59 términos.
- **M21**: el lint de `HelpTests` compara sin distinguir mayúsculas y tiene la lista ampliada (tablas, clases, carga masiva, `ABS(`, `D:\`, `~/Content` y términos de fórmula y algoritmo). Única excepción: `~/Content` en `_LayoutAyuda` (bundles y logo legítimos). «Algoritmo Genético» no se prohíbe porque es una etiqueta visible en pantalla. Nueva prueba `VistasAyuda_CadaEnlaceDeAyudaApuntaAUnaAccionExistente`: por reflexión, cada `Url.Action("X", "Help")` de Views\Ayuda, `_LayoutAyuda` y `_MenuAyuda` debe apuntar a una acción existente de HelpController.
- **M22**: `aria-label="Mostrar u ocultar el menú"` en `#sidebarCollapse`; `aria-hidden="true"` en todos los iconos `<i>` de las vistas de ayuda, el layout y el menú; `scope="col"` en todas las cabeceras `<thead>` de las tablas de ayuda.

Verificación:
- `MSBuild DPI.sln`: sin errores.
- `vstest DPI.Tests.dll`: **140/140 correctas** (138 + `RowData_PedidoOCodigoVacios` + `VistasAyuda_CadaEnlaceDeAyudaApuntaAUnaAccionExistente`).
- Base de datos: 0 proyectos de prueba restantes.
- aspnet_compiler sobre una copia nueva (bin, Views, Web.config, Global.asax): sin errores.
- IIS Express propia en el puerto 53987: las 13 URLs devuelven 200 con su `<h2>`; Pantalla(Warehouse/Ubicar) → 302 a /Help/Algoritmo; origen externo → 302 a /Help. La instancia se detuvo después.
- Finales de línea LF y BOM conservados en todos los ficheros tocados.

No verificado: la instancia del usuario en 53469 (no se usó); el caso M4 se comprobó leyendo el código, sin una descarga real.

## Tarea E: manual actualizado al nuevo comportamiento de las importaciones

Fuente de verdad: el código, no el informe de verificación antiguo. Revisé `RowDataCsv.cs`, `clsIS_Rowdata.cs`, `MaestroExcel.cs`, `clsIS_Articulo.cs`, `ImportService.cs`, `BackgroundProcessBase.cs` (prefijo `Error: `), `RowDataController`, `ArticuloController`, `WarehouseController` (recuento de descartes, `UbicacionesXLS`) y las vistas `Articulo\Index`, `RowData\Datos`, `RowData\Relaciones`, `Warehouse\Actualizar` y `Warehouse\Ubicaciones`. También las pruebas `RowDataCsvTests`, `MaestroExcelTests`, `ImportacionEstructuraTests` y `CorreccionesMenoresTests`, y la spec 2026-12-23. Los literales citados se copiaron del código.

Cambios por página:
- **Importacion** (reescrita entera):
  - Aviso inicial «todo o nada».
  - Esquema: las líneas que no casan con el maestro se descartan al actualizar, y la pantalla dice cuántas. Reglas de coincidencia: no importan las mayúsculas ni los espacios finales; sí importan los ceros a la izquierda, las tildes (CAFE ≠ CAFÉ) y los espacios iniciales en el RowData.
  - Maestro:
    - Formato y columnas: lectura por nombre en cada hoja; `Descripción` con tilde admitida; código de hasta 50 caracteres, con los espacios de los extremos recortados.
    - Peso: celda numérica o texto con punto decimal; redondeo al entero más próximo con 0,5 → 1; peso 0 admitido con aviso; aviso «Cuidado» del peso entero.
    - Tabla de reglas. Se quitaron los «Cuidado» de defectos ya corregidos. Se mantienen o añaden como «Cuidado»: hojas ocultas, celdas con error de Excel, caracteres fuera de Windows-1252 → «?» y peso entero.
    - «Qué hace el programa» y errores frecuentes con los mensajes nuevos literales: hoja sin columnas, columna repetida, filas con hoja y fila, duplicados, «El archivo no contiene artículos.», «no es un libro de Excel válido…» y «Se ha producido un error durante la importación.».
  - RowData:
    - Formato: `.csv` sin distinguir mayúsculas; finales CRLF, LF o CR; UTF-8 con o sin BOM, UTF-16 con BOM o ANSI.
    - Columnas: pedido y código de 1 a 50 caracteres; fecha solo dd/mm/aaaa o d/m/aaaa, sin hora; cantidad entera con signo.
    - Reglas nuevas: líneas en blanco o con solo `;` ignoradas; `;` final y columnas sobrantes vacías toleradas; comillas aceptadas. Se mantienen o añaden como «Cuidado»: orden de las columnas, salto de línea dentro de comillas, fichero casi-UTF-8 leído como ANSI (`CAFÃ‰`) y caracteres fuera de Windows-1252.
    - Validación previa con número de línea (hasta 10 y «(y N más)»), progreso «En progreso (validando el archivo|importando)» y errores nuevos literales.
  - Lista de comprobación y consejos de Excel actualizados. Se quitaron los consejos sobre finales de línea y líneas en blanco, y se añadió «CSV UTF-8».
- **Maestro**: el Total de líneas se actualiza; avisos de pesos (con los textos del código y el recuadro «Avisos de la importación»); todo o nada sin vaciar el maestro; sin botón Detener (comprobado en la vista); el mensaje de error empieza siempre por «Error:», con un ejemplo.
- **RowData**: pasos con las dos fases de progreso; todo o nada; aviso de descartes en la actualización; errores de inicio que ahora sí se ven («Error: Formato de archivo no soportado.», etc.). Eliminados el «Cuidado» del RowData perdido, LF, -1 y F5.
- **Mensajes**: secciones de Maestro, RowData y Actualización reescritas con los mensajes nuevos. Matriz: repuestos «Se ha alcanzado el límite de memoria. No se pueden cargar más filas.» y «Ocurrió un error inesperado al cargar las filas.», más el genérico «Ocurrió un error al cargar los datos.». Excel: solo «Ocurrió un error al generar el archivo Excel.».
- **Variables**: longitudes a 50 (maestro y RowData); `Descripcion` admite tilde; redondeo del peso; Unidades = Cantidad(Unds).
- **Actualizar**: aviso de descartes con su literal (singular y plural; nada si 0). Leyenda del reloj sin la salvedad del paso 4 (corregido: ids `tabIndicadores`). Tras un error, el botón vuelve a estar disponible (ya no hay que recargar).
- **DatosCalculados**: repuestos los dos mensajes del servidor de la matriz y el genérico.
- **Resultados**: si falla la exportación no se descarga ningún fichero. La reimportación solo borra los resultados si termina bien.
- **Index**: formatos .xlsx, .xls y .xlsm; la reimportación borra los calculados solo si tiene éxito.

**Corrección de un defecto introducido en el Fix round 1** (detectado ahora): la sustitución automática de `scope="col"` había convertido todas las `<thead>` en `<th scope="col"ead>` (12 páginas; el HTML se mostraba, pero mal formado). Está corregido y lo cubre una prueba nueva.

Pruebas (`HelpTests`):
- Lint: añadidos `BULK` y `ADMINISTER`. Para que siga en verde se reformularon «fórmulas» y «crucen» como «se calculan en Excel» y «coincida».
- Nueva `Manual_MensajesClaveExistenEnElProgramaYEnElManual`: 21 literales de las importaciones, de la matriz, de Excel y de descartes. Cada uno debe existir en el código de producción (.cs/.cshtml fuera de Views\Ayuda, `_bak*`, bin y obj) y estar citado en el manual.
- Nueva `Manual_NoDescribeComportamientosObsoletos`: comprueba que el manual no contiene «Carga masiva», «truncar», «DBNull», «ColumnName», «cliente bcp», «Invalid file signature», «Error durante la importación:», «al par», «10 caracteres», «Total de líneas: -1», «nvarchar» ni «XXX».
- Nueva `VistasAyuda_EtiquetasDeTablaBienFormadas`.

Verificación:
- `MSBuild DPI.sln`: sin errores.
- `vstest`: **219/219** (216 + 3 nuevas).
- aspnet_compiler sobre una copia nueva: sin errores.
- IIS Express propia en el puerto 53987: las 13 URLs dan 200 con su `<h2>`. La instancia se detuvo después.
- Base de datos: 0 proyectos de prueba.
- BOM y LF conservados.

No verificado con una prueba:
- Hojas ocultas importadas: lo afirma el coordinador y concuerda con que ExcelDataReader lee todas las hojas, pero no hay prueba.
- «Caracteres fuera de Windows-1252 se guardan como ?»: es la conversión a varchar; la tomo de la instrucción del coordinador y no la he probado.
- Excel «CSV UTF-8» y «CSV (delimitado por comas)» con `;` según la configuración regional: comportamiento de Excel, no del programa.
