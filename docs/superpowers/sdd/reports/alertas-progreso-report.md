# Informe: alertas de error y barra de progreso (Maestro de Artículos y RowData)

Status: DONE_WITH_CONCERNS (ver "Dudas")

## Cambio de instrucción durante la tarea
Primero se creó `showMessage` en DPI-common.js (como pedía el brief). Tras la aclaración del usuario se ELIMINÓ
(y sus pruebas) y se usa directamente `showAlert('error', 'Importación', escaparHtml(mensaje).replace(/\r?\n/g, '<br/>'), 'Aceptar')`.
`escaparHtml` vuelve a estar solo en DPI-project.js (se había movido; se ha restaurado tal cual). DPI-common.js queda
como estaba (675 líneas, `showAlert` sin cambios). `escaparHtml` se llama en tiempo de ejecución (tras la carga del
bundle `~/bundles/DPI`, que incluye `~/Scripts/DPI/DPI*`): disponible.

## Problema 2: causa verificada
El servidor sí movía el progreso (0 validando, 20 al insertar, hasta 99 por lote), pero la vista del maestro sondeaba
cada 1.000 ms y ocultaba el panel al recibir «Completado» sin pintar el 100 %; una importación normal termina antes del
primer sondeo, así que la barra se veía al 0 % y desaparecía. RowData sondeaba cada 5.000 ms.

## Cambios
Servidor
- `Models\Clases\clsIS_Articulo.cs`: fases reales: «En progreso (leyendo el archivo)» 0 (solo con `StartImport(byte[])`),
  «En progreso (validando el archivo)» 10-19 (callback por bloques de 5.000 filas), «En progreso (importando): N% completado»
  20-99 por lote (mismo formato que RowData; sustituye a «Importando»/«Importando: N filas procesadas») y «Completado» 100.
  Gancho de pruebas nuevo `internal Action<string,int> AlActualizarEstado` (null en producción) llamado desde un
  `override UpdateStatus` que primero llama a la base (sin cambio de comportamiento).
- `Models\Clases\MaestroExcel.cs`: sobrecarga `Validar(DataSet, Action<int,int> alAvanzar)` (filas revisadas, total)
  cada 5.000 filas y al final; `Validar(DataSet)` delega con null (igual que antes).
- `Controllers\ArticuloController.cs` `GetImportStatus`: devuelve `status` (texto) y `progress` en curso y al completar.
Cliente
- `Views\Articulo\Index.cshtml`: `INTERVALO_SONDEO_MS = 250` (primer sondeo inmediato, `cache: false`), barra con
  `transition: width .25s linear`, texto de fase en `#statusMessage` con `.text()`. `terminarConExito`: barra al 100 %
  y «Importación completada.», y tras `esperaPanel()` = max(`TIEMPO_AL_100_MS` 700, `TIEMPO_MINIMO_VISIBLE_MS` 1000 −
  tiempo ya visible) oculta el panel, pinta tabla/total/avisos y muestra `showAlert('info', ...)`. `terminarConError`
  (inicio servidor/red, sondeo Error/Cancelado/red): oculta el panel sin retardo y `showAlert('error', ..., escaparHtml(...))`.
  Sin `alert(` ni `$.alert`.
- `Views\RowData\Datos.cshtml`: igual (250 ms, transición, `mostrarProgreso(data.Progress, data.Status)`, 100 % antes de
  ocultar con el tiempo mínimo); errores (Cancelado, Error, red del sondeo — antes solo `console.error` y el sondeo moría
  en silencio) en `terminarConError`, que mantiene el texto en el panel y la barra «Error»/«Cancelado» y además muestra
  la ventana; `mostrarErrorInicio` igual + ventana. Éxito con `showAlert('info', ...)`. Las fases del servidor
  (validando 0-40, importando 40-100) llegan ahora cada 250 ms.
- Warehouse (cambio mecánico, mismo texto): `Actualizar.cshtml` (2), `Ubicaciones.cshtml` (2), `Ubicar.cshtml` (4):
  `alert(x)` -> `showAlert('error', '<título>', escaparHtml(x), 'Aceptar')`. `Parametros\Index.cshtml` no usa `alert(`.
Manual (Ayuda)
- `Maestro.cshtml`: el paso del panel cita las tres fases.
- `RowData.cshtml`: «Si algo va mal» describe la ventana + el panel de estado.
- `Mensajes.cshtml`: fila de las fases del maestro; en RowData, los errores y el éxito aparecen además en una ventana.
Pruebas
- Nuevo `DPI.Tests\PantallasImportacionTests.cs` (registrado en el csproj): 7 pruebas (5 estáticas, `Validar` con
  callback, `Maestro_ProgresoPorFasesYPorLote` [BD]: xlsx de 12.000 artículos por `StartImport(byte[])`; TrasLote registra
  52, 85, 99 (estrictamente creciente, ≥ 20, < 100), fases leyendo(0) -> validando(10..19) -> importando(20) -> Completado,
  progreso nunca decreciente; sin esperas temporales salvo el bucle de fin con tope).
- `CorreccionesMenoresTests.cs`: nueva `Articulo_GetImportStatus_DevuelveEstadoYProgreso` [BD] (proceso detenido en el
  lote 1 con TrasLote: `status`="En progreso (importando): 52% completado", `progress`=52; al terminar `Completado`/100);
  actualizadas las regex de Ubicaciones/Actualizar (showAlert) y la de Cancelado de RowData.

## TDD
- RED: `MSBuild DPI.sln` con las pruebas nuevas -> CS1501 (`Validar` no toma 2 argumentos) y CS1061 (`AlActualizarEstado`).
  Las estáticas se escribieron antes de tocar las vistas pero no se ejecutaron en RED (el build ya fallaba); contra las
  vistas antiguas fallan por construcción (`alert(`, `1000`, sin constantes).
- GREEN: clases afectadas 39/39; suite completa tras el cambio de instrucción: **Pruebas totales: 251, Correcto: 251**
  (243 previas + 8 nuevas). (Una ejecución intermedia dio 4 fallos porque las vistas se cambiaron a showAlert mientras
  corría la DLL anterior; tras recompilar, 251/251.)

## Verificación
- `MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m` -> sin errores.
- aspnet_compiler `-v /temp -p <copia en scratchpad sin obj, _bak_accesos, Content\Files, *.edmx>` (incluye Views\Ayuda,
  Shared) -> exit 0. Control: error inyectado en `Articulo\Index.cshtml` -> CS0029 línea 245; repuesto, error en
  `RowData\Datos.cshtml` -> CS0029 línea 250. Copia borrada.
- IIS Express propia (`/path:D:\DESARROLLO\DPI\DPI /port:53991`, PID 43536): `/Articulo/Index` -> 302 a Login;
  `/bundles/DPI` -> 200 con `function showAlert(` y `function escaparHtml(`, sin `showMessage`. Detenida (solo ese PID;
  la del usuario, 31112, intacta).
- BD: solo el proyecto 1061; 0 filas de Articulo/RowData de otros proyectos.
- Finales de línea/BOM (PowerShell, conteo de bytes CR/LF): conservados (CRLF+BOM en vistas Articulo/RowData/Warehouse,
  DPI-common.js y ArticuloController; LF+BOM en Ayuda, DPI-project.js, .cs de Models y pruebas). Nuevo .cs: UTF-8 BOM, LF.

## Autorrevisión / Dudas
- La tecla Esc en showAlert dispara el botón cancelar oculto (comportamiento previo de la biblioteca); no afecta: no se
  usa callback al cerrar.
- `Ubicar.cshtml` línea 238 usa `response.message` cuando la respuesta trae `Success`/`Data` (posible `message`
  undefined -> «Error: undefined»): preexistente, no tocado salvo el cambio mecánico.
- El texto de fase del maestro cambia («Importando…» -> «En progreso (importando): N% completado»); no lo usaba ninguna
  prueba ni vista.
- Con un libro muy grande la lectura (0 %) no tiene progreso intermedio: ExcelDataReader no da el total de filas antes de
  leer; solo cambia de fase.
- ScriptBundle en release (debug=false) minificaría DPI-common.js, que ya usa parámetros por defecto ES6 (preexistente).
