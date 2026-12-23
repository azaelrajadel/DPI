# Informe Tarea 10 (limpieza)

Status: DONE_WITH_CONCERNS

## Hecho
- Borrados (tras busqueda sin referencias vivas): Views\Proyecto\Datos_Generales/Delete/InformeXpl_pdf.cshtml, Views\Shared\_Layout_Default.cshtml, Content\Dimedonde.css, DimPasi.css, DimPasi.csproj.user, Dimedonde.csproj.user, Views\Warehouse\Comparativa.cshtml, ChartArrayBasic.cshtml (raiz). Entradas de DPI.csproj quitadas (Dimedonde.css, Delete, Datos_Generales, ChartArrayBasic; las demas no estaban en el csproj). Comparativa solo aparece comentada (menu y controlador); vmComparativaDistancias (ViewModel) se deja.
- Mantenidos: ProjectActionResult.cs, Views\Proyecto\Index/DatosGenerales.cshtml.
- Namespaces `Dimedonde` -> `DPI.Models.Clases` en clsFileHandler.cs y WarehouseGeneticAlgorithm.cs (nadie los usaba con `using`).
- RowData/Index.cshtml: quitada la `@section Scripts` con jquery.custom-file-input.js (la vista esta viva, la usa RowDataController).
- Session: AccountController.LogOff usa ProyectoSesion.Cerrar(Session) (antes idProyecto=null y opMenu=0; ahora ademas "proyecto"=null); Global.asax Session_Start usa Cerrar(new HttpSessionStateWrapper(Session)) (efecto: opMenu=0 en lugar de sin definir). idUsuario/rol intactos.
- PlantillaController: eliminadas ObtenerArchivo, RutaPlantilla, CarpetaPlantillas y "texto/plano"; ahora `abstract` (Db perezosa intacta). Eliminados 2 tests (RutaPlantilla..., ObtenerArchivo...) y los dobles ServidorFalso/Carpeta que solo ellos usaban.
- D: ProyectoSesion.IdUsuario(s, principal): si principal autenticado y su id != sesion -> devuelve el del principal y lo re-guarda solo si Escribible. Principal NO autenticado nunca se usa. Decision: sin principal autenticado se mantiene el valor de la sesion (o null) en vez de forzar null, porque DalTests/ProyectoControllerTests usan User null con idUsuario en sesion y el filtro dependeria de ello; documentado en el comentario del metodo. Tests: reemplazado LaSesionTienePrioridad por 4 (coinciden; distinta+escribible re-guarda; distinta+solo lectura sin escribir; no autenticado nunca lo usa).
  RED: 2 fallos (esperaba B, era A). GREEN tras implementar.

## Verificacion
- MSBuild DPI.csproj -p:MvcBuildViews=true: 0 errores (ver concerns). MSBuild DPI.sln: 0 errores.
- vstest: 84/84 correctas (83 - 2 + 3 netos).
- BD: 0 filas de prueba en Proyecto.
- grep Dimedonde|DimPasi|DimAccesos en codigo vivo: solo 3 comentarios (IdentityConfig.cs:119, AccountController.cs:96, IdentityModels.cs:26). Quedan en Ayuda/, Scripts/Dimedonde|DimPasi (carpetas de scripts sin referencias, no tocadas), *.pubxml.user, _bak_accesos.

## Concerns
1. MvcBuildViews=true no compila con la carpeta `DPI\_bak_accesos` presente: su Web.config (copia del usuario) da ASPCONFIG "allowDefinition=MachineToApplication". Para verificar la renombre temporalmente a D:\DESARROLLO\DPI\_bak_accesos_tmp_t10 y la devolvi (8 ficheros, intacta). Quien quiera usar MvcBuildViews debe sacar o renombrar ese Web.config.
2. Habia ademas un error de maquina: "No se pudo cargar EntityDesignerBuildProvider" (machine web.config). Lo evite anadiendo en DPI\Web.config `<compilation><buildProviders><remove extension=".edmx"/></buildProviders>`; inocuo para ejecucion (el .edmx lo procesa MSBuild). Original en scratchpad\Web.config.orig; revertir si no se desea.
3. Scripts\Dimedonde y Scripts\DimPasi (js) siguen en disco sin referencias; no estaban en el alcance.

## Fix round 1
- Finales de linea: AccountController.cs y Global.asax.cs reconvertidos a CRLF (BOM y final de fichero como en snapshot 9). `diff --strip-trailing-cr` contra la snapshot: AccountController = using + Cerrar + eliminada la linea opMenu (4 lineas distintas con diff normal); Global.asax = using + Session_Start (3 lineas). Web.config: ya era identico a la snapshot 9 (el revert lo habia restaurado; mi cambio buildProviders ya no esta, por lo que MvcBuildViews volvera a dar el error EntityDesignerBuildProvider de la maquina). Index.cshtml: CR restaurados, solo difiere en la seccion Scripts eliminada (5 lineas). ProyectoSesion.cs, PlantillaController.cs, tests, clsFileHandler, WarehouseGeneticAlgorithm, DPI.csproj: ya eran LF/CRLF como en la snapshot (conteo de CR comparado con script).
- Linea en blanco sobrante de Index.cshtml eliminada; tambien la linea en blanco que dejo la sustitucion en LogOff.
- Scripts\Dimedonde y Scripts\DimPasi: no existen ya en disco; sin referencias en cs/cshtml/js/csproj/config.
- DPI.csproj: las 5 entradas Account estaban malformadas (`ViewsAccountLogin.cshtml`...). Corregidas a `Views\Account\X.cshtml` (ForgotPassword, Login, ResetPassword, SendCode, VerifyCode). Eliminadas `ViewsAccountRegister.cshtml` y `ViewsAccount_ExternalLoginsListPartial.cshtml` (esos ficheros no existen en Views\Account).
- Script de existencia de entradas Content/Compile/None/...: las unicas ausentes son las preexistentes `*_Zone.Identifier_%24DATA` (fontawesome y webfonts); sin tocar.
- MSBuild .sln sin errores; vstest todos correctos.
