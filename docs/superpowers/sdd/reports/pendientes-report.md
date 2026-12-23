# Informe: cierre de pendientes P1-P6

Fecha: 2026-12-23. Proyecto web `D:\DESARROLLO\DPI\DPI` (ASP.NET MVC 5, .NET 4.8), BD local `DPI`.
Pruebas nuevas: `DPI.Tests\PendientesTests.cs` (39 pruebas; proyectos `__pend__` del usuario `u-test-pend`, borrados
en `finally`; dobles hechos a mano).

## Resumen

| # | Qué | Resultado |
|---|---|---|
| P1 | `Parametros/Guardar` devolvía `"Ocurrió un error. " + e.Message` | Mensaje fijo «Ocurrió un error al guardar los parámetros. Inténtelo de nuevo.» + `Trace.TraceError` del detalle; manual actualizado |
| P2 | `Max/Min/Average` sobre listas vacías y `param` nulo | `Ubicaciones` con 0 y «-» en la vista (+ aviso en la tabla); `RowData/Resumen`, `Relaciones`, `RenderTableRows` con parámetros por defecto si falta la fila |
| P3 | Nivel 2 tras el paso 3 aunque falle el paso 4 | Marcador persistente `Proyecto.actualizacionCompleta` (script SQL idempotente + modelo EF) |
| P4 | «Error: undefined» en Ubicar | `mensajeDeRespuesta(response, porDefecto)` en DPI-common.js, usada en Ubicar, Actualizar, Articulo/Index, RowData/Datos, Relaciones y en los fallos de los diálogos comunes |
| P5 | Datos de usuario / `ex.Message` en diálogos HTML | Auditoría completa (abajo); 7 sitios con `ex.Message` cambiados a texto fijo + traza; errores de validación escapados en el cliente; nombre de fichero como texto |
| P6 | Sin antiforgery en las acciones POST/AJAX | Filtro `ValidarAntiForgeryTokenAjaxAttribute` (cabecera o formulario, 403 JSON), aplicado a los 5 controladores de datos; token en el layout y cabecera automática en todas las peticiones jQuery |

## P1. Parametros/Guardar

- `ParametrosController.MensajeErrorGuardar = "Ocurrió un error al guardar los parámetros. Inténtelo de nuevo."`; el
  `catch` traza `Parametros.Guardar (proyecto N): <excepción>` con `System.Diagnostics.Trace.TraceError`.
- Manual: `Views\Ayuda\Mensajes.cshtml` y `Views\Ayuda\Parametros.cshtml` citan el mensaje nuevo (antes «Ocurrió un
  error. <em>…</em>»). `HelpTests`: el mensaje pasa a `MensajesClave` y «Ocurrió un error. <em>» a `TextosObsoletos`.
- Pruebas: `P1_Guardar_ErrorInesperado_MensajeFijoSinDetalle` (BD: el proyecto se borra antes de guardar → la inserción
  de Parametros falla; RED: «Ocurrió un error. An error occurred while updating the entries…»),
  `P1_Guardar_NoDevuelveElMensajeDeLaExcepcion` (fuente).

## P2. Colecciones vacías

Revisión (`grep` de `Max(`, `Min(`, `Average(`, `First(`, `Single(`, `Last(`, `Sum(` en Controllers, Models, Servicios y
vistas):

| Sitio | Veredicto |
|---|---|
| `WarehouseController.Ubicaciones` `ind.Max/Min/Average(distancia)` | **Riesgo real** (0 relaciones mixtas: proyecto pequeño o sin relaciones fuertes) → corregido: 0 si no hay; la vista muestra «-» y la fila «No hay relaciones fuertes entre las referencias A y el resto.» |
| `RowDataController.Relaciones/RenderTableRows/Resumen` `param.valorRelFuerte` con `FirstOrDefault()` nulo | **Riesgo** (proyecto sin fila de Parametros) → `ParametrosDelProyecto()`: la fila o `ParametrosPorDefecto` (como Parametros/Index) |
| `ArticuloController.Resumen` | Sin riesgo (solo `Count()`/ordenaciones); cubierto por prueba |
| `WarehouseController.Ubicaciones` `ViewBag.url = Url.Content("~/Wharehouse/...")` | Código muerto (la vista no lo usa; ruta mal escrita): eliminado |
| `MaestroExcel.cs:136` `Sum` | Sin riesgo (Sum de vacío = 0) |
| `RelacionAnalyzer.ValorRelacionFuerte` `ElementAt` | Ya protegido (T9) |
| `BackgroundService.ActualizarBD` | Ya protegido (`articulos.Count > 0 ? ... : 0`) |
| `AG_K-esimo.cs:112` `.First()` sobre la población | Sin riesgo: población = `nroIndividuos` > 0 (validador) |
| `WarehouseGeneticAlgorithm.cs:48` `.First()` | Clase sin uso (ninguna referencia); no se toca |
| `AG.cs` | Código comentado |

Pruebas (BD): `P2_Ubicaciones_SinRelacionesMixtas_DistanciasCeroSinExcepcion` (RED: `InvalidOperationException: La
secuencia no contiene elementos` en `Enumerable.Max`), `P2_Ubicaciones_ConRelaciones_CalculaLasDistancias`,
`P2_DatosCalculados_SinParametrosNiRelaciones_NoLanzan` (RED: `NullReferenceException` en `RowDataController.Resumen`),
`P2_VistaUbicaciones_SinRelaciones_MuestraGuion` (vista).

## P3. Nivel de menú 2 solo con la actualización completa

### Criterio elegido y por qué

**Marcador persistente `Proyecto.actualizacionCompleta bit NOT NULL DEFAULT 0`** (columna nueva en `Proyecto`), y
`MenuProyecto.Calcular` = nivel 2 si `actualizacionCompleta AND EXISTS(CalcIncidenciaConjunta)`.

- Se pone a **0** al empezar cada uno de los 4 pasos de Actualizar (sentencia autónoma `MenuProyecto.MarcarActualizacion`)
  y, dentro de la transacción de las importaciones con éxito del maestro y del RowData, **justo antes del Commit**
  (`ImportService.InvalidarActualizacion`).
- Se pone a **1** solo cuando el paso 4 (`ActualizarIndicadores`) termina sin excepción (tras Top20 + RelMixtas). Si el
  paso 4 falla, se cae el proceso o se reinicia el pool a mitad, queda en 0: el fallo no puede «subir» el nivel.
- `ProyectoController.Copiar` copia el marcador del origen (la copia lleva sus calculados).
- Migración (`SQL\2026-12-25_actualizacion_completa.sql`): al crear la columna, 1 en los proyectos que ya tienen
  `CalcIncidenciaConjunta` (conservan su nivel; 1061 queda en 1); si ya existe, «sin cambios». `LEEME_despliegue` 5d.

Por qué así y no otra cosa:
- «Hay filas en IndicadoresTop20/RelMixtas»: **descartado**. Con menos de 5 artículos con ventas el Top 20 queda vacío y,
  con pocas relaciones fuertes, RelMixtas también (comprobado: `P3_ProyectoPequeno_SinTop20NiRelacionesMixtas_Nivel2`
  termina bien con 0 relaciones mixtas y debe quedar en 2).
- `Parametros.valorRelFuerte` recalculado: descartado; su valor por defecto (63) y el recalculado no se distinguen de
  forma fiable, y Parametros/Guardar también lo recalcula.
- Columna en `Parametros`: descartada; la fila puede faltar y `sp_CopiarProyecto` copia Parametros con lista de columnas
  explícita (habría que tocar el SP). `Proyecto` siempre existe, la copia se crea en C# y nadie la inserta por SQL.
- Bloqueos: el marcador NO se escribe al principio de la transacción de importación (bloquearía la fila de Proyecto
  que el filtro de proyecto activo lee en cada sondeo de la propia importación durante toda la carga); se escribe justo
  antes del Commit.
- Cambio de esquema mínimo: una columna con valor por defecto (las inserciones existentes por SQL con lista de columnas,
  p. ej. `AyudaImport.CrearProyecto`, siguen funcionando).

### Pruebas P3 (BD)

| Prueba | RED (código anterior) |
|---|---|
| `P3_FallaElPaso4_ElNivelNoSubeA2` (proyecto sin Parametros: pasos 1-3 bien, paso 4 falla) | «Se esperaba <1>, pero es <2>» |
| `P3_Exito_Nivel2_YUnFalloPosteriorDelPaso4_LoBaja` | marcador «Se esperaba <1>, pero es <0>» |
| `P3_CualquierPasoInvalidaElMarcadorAlEmpezar` | «Se esperaba <0>, pero es <1>. paso 1» |
| `P3_ReimportarRowDataOMaestro_BajaElNivel` | pasaba (la importación ya borra los calculados); guarda de regresión |
| `P3_ImportacionFallida_ConservaElNivel` | marcador 0 |
| `P3_Copiar_ConservaElMarcador` | marcador de la copia 0 |
| `P3_ProyectoPequeno_SinTop20NiRelacionesMixtas_Nivel2` | pasaba; fija que el criterio no depende de los indicadores |

Pruebas existentes adaptadas (sus «calculados» de prueba ahora incluyen el marcador, como tras una actualización):
`ControladoresTests.CrearIncidencia`, `DalTests.MenuProyecto_Calcular_PorProyecto`, `AyudaImport.CrearCalculados`;
`ModeloEfTests.ProyectoNoTieneCerrado` (8 columnas). Manual: `Ayuda\Actualizar.cshtml` (solo se habilitan si las cuatro
tareas terminan bien), `Ayuda\Index.cshtml` (tabla del menú) y `Mensajes.cshtml` (la fila obsoleta «Error al ejecutar la
tarea: código» con nombres internos `tabPedidos`… se sustituye por el mensaje real «Error en la tarea «…»: …»).

## P4. mensajeDeRespuesta

`Scripts\DPI\DPI-common.js`: `mensajeDeRespuesta(response, porDefecto)` devuelve el primer texto no vacío de `message`,
`Message`, `ErrorMessage`, `ActionMessage` (si `response` es un objeto) o `porDefecto` (o `''`). Devuelve texto: los
llamantes lo escapan con `escaparHtml` antes de `showAlert`/`setContent`.

Usos: `Ubicar.cshtml` (inicio — conserva el prefijo «Error: » del manual —, error HTTP del inicio, proceso ajeno, detener,
pausar/reanudar con `.fail` nuevo), `Actualizar.cshtml` (`mensajeErrorTarea`), `Articulo\Index.cshtml` (inicio y estado,
error HTTP con `xhr.responseJSON`), `RowData\Datos.cshtml` (inicio, error HTTP del sondeo), `RowData\Relaciones.cshtml`
(`mensajeErrorFilas`) y los 4 `.fail` de `formSubmit`/`ajaxRequest*` (antes «Ocurri&oacute; alg&uacute;n error.» fijo).
Para que `ErrorMessage` no tape el texto real, `ProyectoActivoAttribute` pone «Seleccione un proyecto» también en
`ErrorMessage` (antes quedaba el valor por defecto «Ocurrió algún error») y `ActionType = "error"`. En Ubicar, si falla el
inicio se vuelve a mostrar el panel con el botón *Iniciar Ejecución* (antes quedaba oculto).

Pruebas: `P4_VistasUsanMensajeDeRespuesta_YNoLeenMessageDirectamente` (regex: ninguna vista lee
`response|data|result|respuesta .message/Message/ErrorMessage/ActionMessage`), `P4_MensajeDeRespuesta_DefinidaEnDpiCommon`,
`P4_MensajeDeRespuesta_Comportamiento` (la función extraída del .js se ejecuta con `cscript` JScript: 12 casos),
`P4_RechazoDelProyectoActivo_LlevaErrorMessage`. Adaptadas: `IndicadoresTests.Actualizar_Vista_MuestraElMensajeDelServidor`
y `CorreccionesMenoresTests.Relaciones_MuestraElMensajeDelServidorComoTexto` (comprobaban el `||` antiguo).

## P5. Auditoría de mensajes y HTML

Política resultante: los `ActionMessage`/`ErrorMessage` de `ProjectActionResult` se pintan como HTML (`formSubmit`,
`ajaxRequest*`, `showAlert`): el servidor solo pone textos fijos o datos codificados con `HttpUtility.HtmlEncode`; los
`message` de las acciones `{ success, message }` son TEXTO y las vistas los escapan (`escaparHtml`/`.text()`). `showAlert`
no se ha cambiado.

### Servidor (Controllers, Filters)

| Archivo:línea (actual) | Mensaje | Veredicto |
|---|---|---|
| ParametrosController.cs:80 | `ErrorMessage` del catch | **Corregido** (era `e.Message`) → fijo + traza |
| ParametrosController.cs:93 + `Errors` | validación (los errores de enlace pueden citar el valor tecleado) | Texto fijo; los `Errors` se **escapan ahora en el cliente** (5 sitios de DPI-common.js) |
| ArticuloController.cs:127 (Importar) | `message` del catch | **Corregido** (era `e.Message`) → `MensajeErrorImportar` + traza |
| ArticuloController.cs:201 (ActVentasPedidos, sin uso en vistas) | `ErrorMessage` | **Corregido** (era `"Ocurrió un error. " + e.Message`, HTML) → fijo + traza |
| ArticuloController.cs:146 (GetImportStatus) | `message = status.Status` (cita valores del Excel) | Texto; la vista lo escapa (`terminarConError` → `escaparHtml`) — OK |
| ArticuloController.cs:104/108/120/130/141 | fijos | OK |
| RowDataController.cs:174 (Importar) | `message` del catch | **Corregido** (era `ex.Message`) → `MensajeErrorImportar` + traza |
| RowDataController.cs:202 (DetenerImportacion) | `message` del catch | **Corregido** (era `ex.Message`) → fijo + traza |
| RowDataController.cs GetImportStatus | `ImportStatus.Status` (cita valores del CSV) | Texto; Datos.cshtml lo pinta con `.text()` y `escaparHtml` — OK |
| RowDataController.cs:142/146/164/168/280 | fijos | OK |
| WarehouseController.cs:497/514/531 (Detener/Pausar/Reanudar) | `"…: " + ex.Message` | **Corregido** → fijo + traza |
| WarehouseController.cs:106 (`ErrorDeTarea`), 349, 361, 366, 378, 389, 491, 509, 526 | fijos | OK |
| WarehouseController OptimizationStatus `maxGlobalValues` (descripciones) | datos | Ubicar los pinta con `.text()`/`.attr()` — OK |
| ProyectoController.cs:230 (Copiar) | nombre del proyecto | Ya `HtmlEncode` (T7) — OK, fijado por prueba |
| ProyectoController.cs:94/118/133/179/191/226/243/259/308/317 | fijos | OK |
| ManageController.cs:276 (ChangePassword) | `"Ocurrió un error. " + ex.Message` | **Corregido** → fijo + traza (los `Errors` se escapan en el cliente) |
| AccountController (Login) | «El usuario {0} no tiene otorgado acceso…» con el nombre tecleado | `ModelState` → resumen de validación de Razor (codificado) — OK |
| ProyectoActivoAttribute.cs:64 | fijo | OK (ahora también en `ErrorMessage`) |
| ValidarAntiForgeryTokenAjaxAttribute.cs:90-91 | fijo | OK |

### Cliente (`.html(`, `innerHTML`, `append`, diálogos)

| Archivo | Veredicto |
|---|---|
| DPI-common.js `formSubmit`/`ajaxRequest*` `setContent(ActionMessage/ErrorMessage)` | HTML del servidor según la política (fijos o codificados) — OK |
| DPI-common.js `response.Errors[i].Value` (5 sitios) | **Corregido**: `escaparHtml(...)` |
| DPI-common.js `.fail` (4 sitios) | **Corregido**: `escaparHtml(mensajeDeRespuesta(m.responseJSON, 'Ocurrió algún error.'))` |
| DPI-common.js `resetValidation` `.html("")` | constante — OK |
| jquery.custom-file-input.js `$label.find('span').html(fileName)` | **Corregido**: `.text(fileName)` (nombre del fichero elegido) |
| DPI.js `.html(new Number(valor)...)` | número — OK; `calcularResultados` (sin uso) pinta `ActionMessage/ErrorMessage` según la política |
| DPI-project.js confirmaciones de eliminar/copiar | nombre con `escaparHtml` (T7) — OK |
| Actualizar.cshtml `.html('<i …>')` | constantes — OK; alertas con `escaparHtml` |
| RowData\Datos.cshtml `$('#tableBody').html(data)` | vista parcial Razor (codificada) — OK |
| RowData\Relaciones.cshtml `.append(data)` | vista parcial Razor — OK; errores con `.text()` |
| Articulo\Index.cshtml `updateTable` / avisos | `escaparHtml` / `.text()` — OK |
| Ubicar.cshtml tabla de máximos | `.text()`/`.attr()` — OK |
| Ubicaciones.cshtml | Razor; alertas con texto fijo escapado — OK |
| RowData\Index.cshtml (vista sin acción; código muerto) | usa `escaparHtml` — OK |
| `fetch(` / `XMLHttpRequest` directos | ninguno (prueba) |

Pruebas: `P5_ProyectoConNombreHtml_LosMensajesNoLoPintanCrudo` (nombre `<img src=x onerror=alert(1)>` en Cargar,
DatosGenerales, Copiar y Eliminar), `P5_ImportarMaestro_ExcepcionConHtml_MensajeFijo` y
`P5_ImportarRowData_ExcepcionConHtml_MensajeFijo` (RED: devolvían `<b>fallo</b> en C:\ruta`),
`P5_ErrorDeImportacionConHtml_SeDevuelveComoTextoYLaVistaLoEscapa` (CSV con `<b>3</b>`: JSON con el texto; vistas lo
escapan), `P5_Controladores_NoDevuelvenExMessage` (ninguna línea no comentada de Controllers usa `e.Message`/`ex.Message`),
`P5_DpiCommon_EscapaLosErroresDeValidacion`, `P5_SelectorDeFichero_PintaElNombreComoTexto`.

## P6. Antiforgery (CSRF)

### Servidor

`DPI\Filters\ValidarAntiForgeryTokenAjaxAttribute.cs` (`FilterAttribute, IAuthorizationFilter`, `Order = 0`):
- Métodos validados: todos salvo GET, HEAD, OPTIONS y TRACE (POST, PUT, DELETE, PATCH).
- Token: cabecera `RequestVerificationToken`, si no `__RequestVerificationToken`, si no el campo de formulario
  `__RequestVerificationToken`; cookie `AntiForgeryConfig.CookieName` (en el sitio `/DPI`:
  `__RequestVerificationToken_L0RQSQ2`). Validación: `AntiForgery.Validate(cookie, token)` (método virtual
  `ValidarTokens`, sustituible en pruebas). Falta o fallo de cualquier tipo → rechazo; el detalle solo va a
  `Trace.TraceWarning`.
- Rechazo AJAX: 403 + `TrySkipIisCustomErrors` + JSON `ProjectActionResult { Success=false, ActionType="error",
  ActionMessage = ErrorMessage = «La sesión de seguridad ha caducado. Recargue la página.» }`. No AJAX: 403 sin cuerpo.
- Aplicado a nivel de clase en `ArticuloController`, `RowDataController`, `WarehouseController`, `ParametrosController` y
  `ProyectoController`. Se quitó el `[ValidateAntiForgeryToken]` redundante de `Proyecto/Nuevo` y
  `Proyecto/DatosGenerales` (una sola validación, con la misma respuesta 403; su formulario sigue llevando el token, que
  el filtro acepta) y el comentado de `Parametros/Guardar`.
- `WarehouseController.DetenerOptimizacion/PauseOptimization/ResumeOptimization` no tenían `[HttpPost]` (aceptaban GET y
  se habrían saltado la validación): ahora solo POST (la vista ya las llamaba por POST).
- 19 acciones POST protegidas: Articulo.Importar, ActVentasPedidos; RowData.Importar, GetImportStatus, DetenerImportacion;
  Warehouse.ActualizarTablaPedidos, ActualizarVentasLineas, ActualizarRelacionesProductos, ActualizarIndicadores,
  OptimizeWarehouse, DetenerOptimizacion, PauseOptimization, ResumeOptimization; Parametros.Guardar; Proyecto.Nuevo,
  Cargar, DatosGenerales, Copiar, Eliminar.
- Orden: `[Authorize]` (Order -1) va antes; sin sesión iniciada responde él (AJAX: 200 con `X-Responded-JSON` 401 de
  OWIN; no AJAX: 302 al login). Con sesión, el filtro actúa antes que `[ProyectoActivo]` (filtro de acción).
- `HelpController` (anónimo, GET) y `AccountController`/`ManageController` no se tocan (Login/LogOff siguen con su
  `[ValidateAntiForgeryToken]` de formulario).

### Cliente

- `Views\Shared\_Layout.cshtml`: `<form id="formAntiForgeryDPI" … style="display:none">@Html.AntiForgeryToken()</form>`
  (una vez; el formulario de cerrar sesión y los formularios con su propio token siguen igual: todos comparten la cookie).
- `DPI-common.js`: `$.ajaxPrefilter` (se ejecuta para TODA petición jQuery, incluidas `$.post`, FormData y las que
  tuvieran `global:false`; equivale a `ajaxSetup({beforeSend})`) añade `RequestVerificationToken` a las peticiones que
  no son GET/HEAD/OPTIONS/TRACE y son del mismo origen (`opciones.crossDomain` de jQuery + `esMismoOrigen(url)`). El token
  se lee en cada petición del formulario oculto (o, si faltara, del primer campo de la página).
- `formSubmit` con `antiForgeryToken=true` seguía mandando su cabecera `__RequestVerificationToken` y los formularios
  de Nuevo/DatosGenerales serializan el campo: no se duplica nada que moleste (el filtro toma la primera cabecera).
- No hay `fetch(` ni `XMLHttpRequest` directos en Scripts\DPI ni en Views (prueba).
- Los errores 403 llegan al `.fail`/`error` de las peticiones: los diálogos comunes y las vistas de P4 muestran el mensaje
  del servidor con `mensajeDeRespuesta(xhr.responseJSON, …)`.

### Pruebas P6

- `P6_ControladoresDeDatos_TienenElFiltroAntiforgery` (reflexión: los 5 controladores, `[HttpPost]` en las acciones del
  algoritmo y en DetenerImportacion, sin `[ValidateAntiForgeryToken]` redundante).
- `P6_PostSinToken_CadaAccion_403YNoSeEjecuta`: recorre por reflexión las 19 acciones `[HttpPost]` y las invoca con el
  pipeline real de MVC (`ControllerActionInvoker`: `[Authorize]`, el filtro, `[ProyectoActivo]`), usuario autenticado y
  sin token → 403 + JSON con el mensaje. RED (stub): la acción llegaba al enlace de modelo (`NotImplementedException` en
  `Request.Unvalidated` del doble), es decir, se ejecutaba.
- `P6_PostNoAjaxSinToken_403`, `P6_GetSinToken_NoSeValida` (200, responde el filtro de proyecto activo),
  `P6_SinAutenticar_AuthorizeActuaAntes` (401).
- Con doble de la validación: `P6_Filtro_TokenEnCabecera_Pasa` (las dos cabeceras), `P6_Filtro_TokenEnFormulario_Pasa`,
  `P6_Filtro_TokenNoValido_403SinDetalles` (ejecuta el resultado: 403, `TrySkipIisCustomErrors`, JSON sin el detalle de la
  excepción), `P6_Filtro_SinCookieOSinToken_403SinLlamarALaValidacion`, `P6_Filtro_GetHeadOptions_NoValida` (y
  PUT/DELETE/PATCH sí), `P6_Filtro_NoAjax_403SinJson`.
- Con la validación REAL de `System.Web.Helpers.AntiForgery` (tokens de `AntiForgery.GetTokens` en un `HttpContext.Current`
  simulado con usuario autenticado; funcionó sin configurar `machineKey`):
  `P6_FiltroReal_TokensValidos_EnCabeceraYEnFormulario_Pasan_YManipulados403` (válidos en cabecera y en formulario pasan;
  token con un carácter cambiado, pareja de otra generación y texto basura → 403) y `P6_FiltroReal_TokenDeOtroUsuario_403`.
- Cliente: `P6_Layout_EmiteElTokenEnUnFormularioOculto`, `P6_DpiCommon_AnadeLaCabeceraATodasLasPeticionesAjax`.

### Verificación con IIS Express propia

Copia de `.vs\DPI\config\applicationhost.config` en el scratchpad con el puerto 53987, `iisexpress /config:… /site:DiCalPasi`
(PID propio, detenido al acabar; la IIS Express del usuario en 53469 sigue escuchando):
- `GET /DPI/Account/Login` → 200; el formulario oculto `formAntiForgeryDPI` con su campo y el del formulario de login
  (2 campos); cookies `__RequestVerificationToken_L0RQSQ2` y `ASP.NET_SessionId`.
- `POST /DPI/Account/Login` con el token del formulario de login y usuario inexistente → 200 (vuelve el formulario: el
  token se valida); con el token del formulario oculto del layout → 200; sin token → 500 (comportamiento previo del
  `[ValidateAntiForgeryToken]` del login).
- `POST /DPI/Proyecto/Eliminar/1` sin autenticar: AJAX → 200 con `X-Responded-JSON: {"status":401,…Login…}`; no AJAX →
  302 a `/DPI/Account/Login?ReturnUrl=…` ([Authorize] actúa antes que el filtro).
- No se pudo probar una sesión autenticada (no hay credenciales de prueba): el 403 con sesión iniciada lo cubren las
  pruebas de pipeline y las de validación real.

## Manual (Views\Ayuda)

`Algoritmo.cshtml` (pausar/reanudar sin «: …») y `Actualizar.cshtml` («Si algo va mal»: la fila «Error al ejecutar la
tarea: código» con `tabPedidos`… se sustituye por el mensaje real). `Mensajes.cshtml`: fila nueva «La sesión de seguridad ha caducado. Recargue la página.» (General) con su solución;
«No se ha podido iniciar la importación…» (Maestro y RowData); fila de Actualización sustituida (mensaje real, sin nombres
internos, y menú en gris si falla); Parámetros con el mensaje nuevo; «Error al pausar/reanudar la optimización. Recargue
la página.»; «No hay relaciones fuertes entre las referencias A y el resto.» (Resultados). `Parametros.cshtml`,
`Actualizar.cshtml`, `Index.cshtml` (menú). `HelpTests`: 6 mensajes clave nuevos y 5 textos obsoletos nuevos (incluidos
`tabPedidos`/`tabIndicadores`); lint de términos internos en verde.

## Archivos

Nuevos: `DPI\Filters\ValidarAntiForgeryTokenAjaxAttribute.cs`, `SQL\2026-12-25_actualizacion_completa.sql`,
`DPI.Tests\PendientesTests.cs`.
Modificados: `DPI\Controllers\{Parametros,Warehouse,Articulo,RowData,Proyecto,Manage}Controller.cs`,
`DPI\Filters\ProyectoActivoAttribute.cs`, `DPI\Servicios\MenuProyecto.cs`, `DPI\Models\Clases\{ImportService,clsIS_Rowdata,clsIS_Articulo}.cs`,
`DPI\Proyecto.cs`, `DPI\DPI.edmx` (SSDL, CSDL y mapeo), `DPI\DPI.csproj`, `DPI\Scripts\DPI\DPI-common.js`,
`DPI\Scripts\DPI\jquery.custom-file-input.js`, `DPI\Views\Shared\_Layout.cshtml`, `DPI\Views\Warehouse\{Ubicar,Ubicaciones,Actualizar}.cshtml`,
`DPI\Views\Articulo\Index.cshtml`, `DPI\Views\RowData\{Datos,Relaciones}.cshtml`, `DPI\Views\Ayuda\{Mensajes,Parametros,Actualizar,Index}.cshtml`,
`DPI\Views\Ayuda\Algoritmo.cshtml`, `SQL\LEEME_despliegue_proyectos.md` (punto 5d),
`DPI.Tests\{DPI.Tests.csproj,ControladoresTests,DalTests,ImportacionEstructuraTests,ModeloEfTests,IndicadoresTests,CorreccionesMenoresTests,PantallasImportacionTests,HelpTests}.cs`
(el .csproj de pruebas referencia ahora `System.Web.WebPages`).

Pruebas existentes adaptadas y por qué (todas por cambios de comportamiento pedidos, no para tapar fallos):
- `ControladoresTests.CrearIncidencia`, `DalTests.MenuProyecto_Calcular_PorProyecto`, `AyudaImport.CrearCalculados`:
  simulan una actualización completa → ahora también ponen el marcador (P3).
- `ModeloEfTests.ProyectoNoTieneCerrado`: Proyecto tiene 8 columnas (P3).
- `IndicadoresTests.Actualizar_Vista_MuestraElMensajeDelServidor`, `CorreccionesMenoresTests.Relaciones_MuestraElMensajeDelServidorComoTexto`,
  `PantallasImportacionTests.Articulo_Index_ErroresConShowAlertEscapadoSinAlertDelNavegador`: buscaban el `||` antiguo;
  ahora `mensajeDeRespuesta(...)` (P4).
- `CorreccionesMenoresTests.RenderTableRows_ErrorInesperado_JsonConMensajeYAllowGet`: provocaba el error con un proyecto
  sin Parametros, que ya no falla (P2); ahora con un índice de inicio fuera de la matriz (-1).
- `HelpTests`: mensajes clave y textos obsoletos nuevos.

## Autorrevisión

- Completitud: P1-P6 hechos; P3 con criterio persistente (no frágil) y migración que conserva el nivel de los proyectos
  existentes.
- Disciplina: sin cambios de tipos de columnas, RCSI ni del login `dpi`; los finales de línea mixtos de
  `WarehouseController.cs` se conservan (3 CRLF como antes); `showAlert` sin cambios.
- Calidad: el filtro falla cerrado (cualquier excepción de validación → 403) y no filtra detalles; el token solo se envía
  al mismo origen.

## Preocupaciones / notas

- `ManageController.ChangePassword` (fuera de los 5 controladores pedidos) sigue sin validación antiforgery (atributo
  comentado de origen); ahora recibe la cabecera, pero nadie la valida. Riesgo bajo (exige la contraseña actual).
  Recomendación: añadir `[ValidarAntiForgeryTokenAjax]` a `ManageController` en otra tarea.
- `RowData\Index.cshtml` es una vista sin acción (código muerto, llama a `SubirArchivoCSV`/`CargarDatosPorBatch`, que no
  existen); no se ha tocado.
- `WarehouseGeneticAlgorithm.cs` (sin referencias) conserva un `.First()` sin proteger; no se usa.
- Despliegue: el script `2026-12-25_actualizacion_completa.sql` debe ir con la nueva web (el modelo EF espera la
  columna). Las páginas abiertas antes del despliegue no tienen el formulario oculto: sus POST AJAX recibirán 403 con
  «La sesión de seguridad ha caducado. Recargue la página.» hasta recargar (comportamiento buscado).
- No se pudo probar con IIS Express una sesión autenticada (sin credenciales); cubierto por pruebas de pipeline y de
  validación real.

## Verificación

- RED (código original con stubs de constantes y un filtro vacío): `vstest /TestCaseFilter:FullyQualifiedName~PendientesTests`
  → 39 pruebas, 4 correctas, 35 con error (las RED citadas arriba).
- GREEN: mismas 39 → **39/39**.
- `MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m` → sin errores.
- Suite completa (1.ª ejecución): 303 pruebas, 300 correctas, 3 con error por expectativas antiguas de pruebas/manual
  (`RenderTableRows_ErrorInesperado…`, `Manual_NoDescribeComportamientosObsoletos` — `Ayuda\Actualizar.cshtml` y
  `Algoritmo.cshtml` aún citaban los mensajes antiguos —, `Articulo_Index_ErroresConShowAlert…`); corregidas (ver
  «Pruebas existentes adaptadas») y comprobadas con filtro.
- Suite completa final (`vstest DPI.Tests.dll`, 10,05 min): **Pruebas totales: 303, Correcto: 303** (264 previas + 39).
- `aspnet_compiler -v /temp -p <copia sin obj, _bak_accesos, Content\Files, TestResults, *.edmx>` → exit 0 (todas las
  vistas, incluidas Shared, Warehouse, Parametros, Articulo, RowData, Proyecto y Ayuda); controles con error inyectado
  en la copia: `Warehouse\Ubicaciones.cshtml(159)` y `Ayuda\Actualizar.cshtml(76)` → `CS0029`, exit 1. Copias borradas.
- `sqlcmd -S localhost -E -C -d DPI -b -i SQL\2026-12-25_actualizacion_completa.sql` dos veces → exit 0 las dos
  (1.ª: «Columna … creada (1 en los proyectos con relaciones calculadas)»; 2.ª: «ya existe: sin cambios»).
  `sys.foreign_keys WHERE is_not_trusted = 1` → 0. Modelo EF: SSDL, CSDL y mapeo con `actualizacionCompleta`
  (`ModeloEfTests` verde; las pruebas de BD leen y escriben la entidad).
- BD al final: solo el proyecto 1061 (ninguna fila de prueba; 0 filas de otros proyectos en Articulo, RowData, Pedido,
  CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20 y Parametros). **1061 sin cambios de datos**: 800
  artículos, 1.000.000 líneas de RowData, Calc 224.015, RelMixtas 217, Top20 160, valorRelFuerte 478, y
  `actualizacionCompleta = 1` (puesto por la migración: tenía la actualización completa) → nivel de menú 2.
- Finales de línea/BOM (PowerShell, recuento de bytes): todos los ficheros tocados conservan su estilo
  (CRLF puros: DPI-common.js, _Layout, Ubicar, Ubicaciones, Actualizar, Articulo\Index, RowData\Datos/Relaciones,
  Articulo/RowData/ManageController, ImportService, Proyecto.cs, DPI.edmx, ModeloEfTests; LF: Parametros/ProyectoController,
  MenuProyecto, ProyectoActivoAttribute, clsIS_*, vistas de Ayuda, pruebas; `WarehouseController.cs` mantiene sus 3 CRLF
  preexistentes; BOM como estaba, sin BOM en ProyectoController.cs, Proyecto.cs y jquery.custom-file-input.js como antes).
  Nuevos: `ValidarAntiForgeryTokenAjaxAttribute.cs` y `PendientesTests.cs` UTF-8 con BOM y LF; el .sql UTF-8 sin BOM.
- IIS Express propia (puerto 53987) detenida por su PID; la del usuario (53469) sigue escuchando.
