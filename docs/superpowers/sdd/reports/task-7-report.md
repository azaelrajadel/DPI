# Informe Tarea 7: Módulo Proyecto (controlador, vistas, JS, menú)

Status: DONE

## Qué se hizo

- `DPI\Controllers\ProyectoController.cs` (nuevo, `[Authorize]`):
  - `Index()`: lista los proyectos cuyo `idUsuario` está en `IdsEmpresa(idUsuario)` (por defecto `UsuariosDeLaEmpresa.Ids`), por fecha descendente.
  - `Nuevo()` GET: vista `DatosGenerales` con `ViewBag.esNuevo = true`.
  - `Nuevo([Bind(Include="nombre,cliente,elaborado,aprobado")] Proyecto p)` POST (`[ValidateAntiForgeryToken]`): crea una entidad nueva copiando solo los 4 campos; `idUsuario` de la sesión y `fecha = DateTime.Now`; inserta el Proyecto y `ParametrosPorDefecto.Crear(id)` con `DPIEntities` en UNA transacción (`Database.BeginTransaction`); luego `ProyectoSesion.Abrir(..., 1)`.
  - `Cargar(int id)` POST: `Accesible(id)`, y `opMenu = MenuProyecto.Calcular(new UnidadTrabajoDPI(id))`, `ProyectoSesion.Abrir`.
  - `DatosGenerales(int? id)` GET (sin id: el proyecto activo; si no hay ninguno, redirige a Index; no accesible: `HttpNotFound`).
  - `DatosGenerales(int? id, [Bind(Include=...)] Proyecto p)` POST (`[ValidateAntiForgeryToken]`): el id sale de la ruta y se valida con `Accesible` ANTES de validar el modelo; actualiza solo los 4 campos; crea la fila de `Parametros` si faltara; actualiza `Session["proyecto"]` si es el activo.
  - `Copiar(int id)` POST: `Accesible`, rechazo si `Ocupado(id)` ("El proyecto tiene un proceso en curso"); nombre = origen + "_copia" recortado a 50; nuevo Proyecto del usuario ACTUAL + Parametros por defecto + `sp_CopiarProyecto` (que los sustituye por los del origen si los tiene) en una única transacción; si algo falla, `Success=false` y no queda el destino (el `using` deshace la transacción). Devuelve `Data = { idProyecto }`.
  - `Eliminar(int id)` POST: `Accesible`, rechazo si `Ocupado`; `EXEC sp_EliminarProyecto`; `ProyectoSesion.Cerrar` si era el activo.
  - `protected Proyecto Accesible(int id)`: null si no hay usuario, no existe o `PerteneceALaEmpresa` es false -> respuesta "no encontrado" (`Success=false`, `ErrorMessage = MensajeNoEncontrado`, o `HttpNotFound` en la vista GET), sin modificar nada.
  - Puntos de extensión `protected virtual`: `PerteneceALaEmpresa` (-> `UsuariosDeLaEmpresa.Pertenece`), `IdsEmpresa` (-> `UsuariosDeLaEmpresa.Ids`), `Ocupado` (-> `ProyectoOcupado.Hay`), `EjecutarCopia(DPIEntities, origen, destino)` (-> `sp_CopiarProyecto`).
  - `IdUsuario()`: `Session["idUsuario"]`; si se perdió la sesión pero sigue la autenticación, `User.Identity.GetUserId()` y lo repone en sesión (para que `[ProyectoActivo]` también funcione).
- `DPI\Models\Clases\ProyectoOcupado.cs` (stub `Hay => false`, la Tarea 8 lo sustituye).
- `DPI\Models\Clases\clsProyecto.cs`: `[MetadataType]` en clase parcial `Proyecto` (Display en español, `nombre`/`cliente` Required + StringLength 50, `elaborado`/`aprobado` StringLength 50, `fecha` dd/MM/yyyy). El modelo generado no se toca.
- `DPI\Views\Proyecto\Index.cshtml` (reemplazado): tabla con Nombre, Cliente, Elaborado por, Aprobado por, Fecha, Abrir/Modificar, Copiar, Eliminar; fila activa marcada (`proySeleccionado`) y enlazada a DatosGenerales; nombres en `data-nombre` codificados por Razor (nunca dentro de código JS).
- `DPI\Views\Proyecto\DatosGenerales.cshtml` (nuevo): formulario con AntiForgeryToken, POST por AJAX (`formSubmit` serializando el formulario) a `Nuevo` o `DatosGenerales/{id}`; sin campos ocultos de idProyecto/idUsuario.
- `DPI\Scripts\DPI\DPI-project.js` (reescrito): `DPIProyecto` (URLs fijadas por la vista con `Url.Action`), `confirmarAbandonar`, `createProject`, `openProject`, `removeProject`, `copyProject`, `loadProjects` (enlaza los eventos de la tabla renderizada en servidor), `escaparHtml` para el nombre en los diálogos. Se quitó `ficheroExportar` (sin usos).
- `DPI\Views\Shared\_Menu.cshtml`: primer ítem "Proyectos" (`fas fa-folder-open`, `~/Proyecto/Index`, id `proy-child1`) habilitado con sesión; nombre del proyecto activo (`Session["proyecto"]`, HTML-encoded por Razor) debajo; resto según `Session["opMenu"]` (int, 0 si no existe o sin sesión): >=1 Datos Iniciales (3 opciones) y Configuración de Parámetros; >=2 Datos Calculados (3) y Algoritmo de Ubicación; >=3 Resultado de Ubicaciones. Mismo patrón `disabled` / sin `href` / `aria-disabled` / `tabindex=-1`, mediante dos `@helper`.
- `DPI\Views\Shared\_Layout.cshtml`: quitada la llamada `habilitarOpcionesMenu(@ViewBag.opMenu)` (el menú se habilita en el servidor; esa función tocaba ids de otro programa).
- `DPI\Controllers\DPIController.cs`: `Index`/`Contacto` ya no leen `Session["opMenu"]` (solo `[Authorize]`).
- `DPI\DPI.csproj`: Compile `Controllers\ProyectoController.cs`, `Models\Clases\clsProyecto.cs`, `Models\Clases\ProyectoOcupado.cs`; Content `Views\Proyecto\DatosGenerales.cshtml` (Index.cshtml y DPI-project.js ya estaban).
- `DPI.Tests\ProyectoControllerTests.cs` + registro en `DPI.Tests.csproj`.
- Vistas antiguas `Datos_Generales.cshtml`, `Delete.cshtml`, `InformeXpl_pdf.cshtml` NO se tocan (Tarea 10).

## Pruebas (TDD)

Pruebas en `ProyectoControllerTests` (19): subclase `ProyectoControllerPrueba` que sobrescribe `PerteneceALaEmpresa`/`IdsEmpresa` (empresa simulada {u-test-t7, u-test-t7-colega}; `u-test-t7-ajeno` de otra), `Ocupado` y `EjecutarCopia`; sesión/HttpContext falsos hechos a mano (sin Moq); BD `DPI` real, todos los proyectos de `u-test-t7*` se borran con `sp_EliminarProyecto` en `finally`. No se toca la BD Usuarios.
- Foco 1: Cargar / DatosGenerales GET / DatosGenerales POST / Copiar / Eliminar sobre proyecto de otra empresa -> no encontrado y proyecto sin cambios (Copiar no crea nada; Eliminar deja proyecto y Parametros); Cargar inexistente; Index solo lista propio + colega.
- Nuevo POST con `idUsuario` e `idProyecto` inyectados -> guarda el de la sesión, crea Parametros, abre con opMenu 1.
- Cargar de proyecto de la empresa -> sesión con opMenu 1; DatosGenerales GET propio; POST propio actualiza 4 campos, no cambia propietario, crea Parametros que faltaban, actualiza `Session["proyecto"]`.
- Copiar: nombre de 48 car. + "_copia" -> recortado a 50, copia del usuario actual con Parametros copiados (nroIndividuos 7); origen sin Parametros -> copia con Parametros por defecto; fallo simulado en C# y fallo real del SP (origen -1, THROW 50011) -> no queda proyecto destino; Copiar/Eliminar con proceso en curso -> "El proyecto tiene un proceso en curso".
- Eliminar el activo -> borra y cierra sesión (idUsuario intacto); eliminar otro -> sesión intacta.

RED (antes del controlador):
```
MSBuild DPI.sln -> D:\DESARROLLO\DPI\DPI.Tests\ProyectoControllerTests.cs(418,50): error CS0246: El nombre del tipo o del espacio de nombres 'ProyectoController' no se encontró
```
GREEN:
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m   -> DPI -> ...\DPI\bin\DPI.dll ; DPI.Tests -> ...\DPI.Tests.dll  (0 errores)
vstest.console.exe DPI.Tests.dll -> La serie de pruebas se ejecutó correctamente. Pruebas totales: 49  Correcto: 49
```
BD sin restos (sqlcmd):
```
SELECT COUNT(*) FROM dbo.Proyecto WHERE idUsuario LIKE 'u-test-%' OR nombre LIKE '__test%'  -> 0
Parametros huérfanos -> 0
```
Comprobación extra de vistas (MvcBuildViews sigue en false): `aspnet_compiler` sobre una copia en el scratchpad con solo Views\Shared (sin el antiguo `_Layout_Default`), Views\DPI e Index/DatosGenerales de Proyecto -> compila sin errores. (El sitio completo no precompila por vistas heredadas que ya estaban rotas: `_Layout_Default`/`InformeXpl_pdf` usan `DimPasi`, `Warehouse\Comparativa` usa `vmComparativaDistancias`; no son de esta tarea.)

## Autorrevisión

- Completitud: todas las interfaces del brief y los rulings 1-8 cubiertos. `DPIController` no usa `MenuProyecto.Calcular` (el ruling 6 manda que deje de depender de opMenu).
- Seguridad: id siempre de la ruta validada; `Bind` restringido y además el controlador construye/actualiza la entidad copiando solo los 4 campos (aunque `Bind` no actúe al llamar directo, como en las pruebas); "no encontrado" idéntico para inexistente y ajeno; nombres en la vista vía atributos codificados y `escaparHtml` en diálogos.
- Antiforgery: añadido en los POST de formulario (Nuevo, DatosGenerales). Cargar/Copiar/Eliminar reciben JSON (`{id}`) sin token, igual que DiAlma/Dimodu y el resto de DPI (ver preocupaciones).

## Dudas / preocupaciones

- Cargar/Copiar/Eliminar no validan token antiforgery (convención actual de las apps Dimensia con POST JSON). Mitigación parcial: solo POST, `[Authorize]` y comprobación de empresa. Si se quiere, se puede añadir validación del token en cabecera en una tarea posterior.
- `Session["opMenu"]` puede quedar desfasado hasta que la Tarea 9 lo refresque por petición (previsto).
- Se usó `fas fa-folder-open` para el ítem Proyectos y `fas fa-folder` para el nombre del proyecto activo.

## Fix round 1

Cambios:
- IMPORTANT (XSS): `ProyectoController.Copiar` codifica el nombre con `HttpUtility.HtmlEncode` en `ActionMessage`. Revisados el resto de mensajes de `ProjectActionResult`: Nuevo, DatosGenerales, Cargar y Eliminar usan solo textos fijos. Los `Errors` de validación también son fijos, porque proceden de los atributos de `clsProyecto` y `Bind` solo admite strings; no se codifican porque `showErrorMessages` los pinta con `.text()`. Revisado también el resto del flujo: `Index.cshtml` pinta `@item.nombre` y `data-nombre`, codificados por Razor, y en DatosGenerales el `<h2>` usa `@(...)`, también codificado. `_Menu.cshtml` usa `@proyecto`, codificado. `_Layout.cshtml` no muestra el nombre. `DPI-project.js` pasa el nombre por `escaparHtml` antes de los diálogos.
- Prueba nueva `Copiar_NombreConHtml_ElMensajeLoCodifica`: copia un proyecto llamado `<img src=x onerror=alert(1)>` y comprueba que el mensaje no contiene `<img` y sí `&lt;img`.
- Minor 1: `DPI-project.js` usa `.attr('data-nombre')` en lugar de `.data('nombre')`.
- Minor 2: `Copiar` registra la excepción con `System.Diagnostics.Trace.TraceError`, porque el proyecto no tiene ningún otro mecanismo de log. El usuario sigue viendo el mensaje genérico.
- Minor 3: corregido el comentario de `DatosGenerales.cshtml`. MVC también podría leer un `id` del cuerpo, y la seguridad está en `Accesible(id)`.
- Minor 4: eliminadas `deshabilitarOpcionesMenu` y `habilitarOpcionesMenu` de `DPI-common.js`. La búsqueda en DPI, excluyendo bin, obj y _bak_accesos, solo las encontró en su propia definición; el único llamador está en `_bak_accesos\_Layout.cshtml`, que no se usa.

RED (prueba nueva antes del arreglo):
```
Con error Copiar_NombreConHtml_ElMensajeLoCodifica
Error de StringAssert.DoesNotMatch. La cadena 'Se ha creado el proyecto <img src=x onerror=alert(1)>_copia.' coincide con el patrón '<img'.
```
GREEN:
```
MSBuild D:\DESARROLLO\DPI\DPI.sln -nologo -v:m -> DPI -> ...\DPI.dll ; DPI.Tests -> ...\DPI.Tests.dll (0 errores)
vstest DPI.Tests.dll -> Correctas Copiar_NombreConHtml_ElMensajeLoCodifica ; La serie de pruebas se ejecutó correctamente. Pruebas totales: 50  Correcto: 50
sqlcmd: proyectos de prueba (idUsuario LIKE 'u-test-%') = 0 ; Parametros huérfanos = 0
```
