# SDD ledger — plan: D:\DESARROLLO\DPI\docs\superpowers\plans\2026-12-18-dpi-proyectos.md

Adaptacion: SIN git. Instantaneas de fuentes en D:\Copia_Seguridad\DPI_snap\<N> (scripts: docs\superpowers\sdd\snap.sh, pkg.sh, brief.sh).
Spec: D:\DESARROLLO\DPI\docs\superpowers\specs\2026-12-18-dpi-proyectos-design.md (autoridad vinculante).
Backups: BD D:\Copia_Seguridad\DPI_previo_proyectos.bak (verificado); codigo snapshot 0.

## Preflight (tabla)
| Par / tarea | Produce vs consume | Hallazgo |
|---|---|---|
| T1-T3 | T1 test_aislamiento.sql usa SP de T3 y esquema de T2 | ok (rojo intencional hasta T3) |
| T2-T3 | T3 asume columnas idProyecto/vistas de T2 | ok |
| T2-T4 | edmx refleja esquema de T2 (Parametros sin id, PK idProyecto) | ok |
| T4-T5 | T5 usa Parametros, AspNetUsers.idEmpresa de T4 | ok |
| T5-T6 | T5 `MenuProyecto.Calcular(UnidadTrabajoDPI)` usa UnidadTrabajoDPI(int) que es de T6 | CONFLICTO -> Ruling 1 |
| T6-T9 | web no compila entre T6 y T9 | Ruling 2 |
| T7-T8 | T7 usa ProyectoOcupado (plan lo crea en T8) | CONFLICTO -> Ruling 3 |
| T8-T9 | T9 usa Para(idProyecto), ArchivosImportacion | ok |
| T7-T10 | T10 borra Views\Proyecto antiguas; T7 crea Index/DatosGenerales en el mismo dir | Ruling 4 |
| T1 DPI.Tests -> DPI.csproj | el proyecto de pruebas compila el web: requiere que DPI compile | Ruling 2 |
| Cada tarea (coherencia interna) | revisadas: tests vs codigo vs archivos coherentes | ok |

## Rulings
- Ruling 1: T5 implementa solo `MenuProyecto.Nivel(bool,bool,bool)`; `MenuProyecto.Calcular(UnidadTrabajoDPI)` se añade en T6 — T5 no puede referenciar un tipo que aun no existe — coste si mal: ninguno.
- Ruling 2: cada tarea debe dejar `MSBuild DPI\DPI.csproj` sin errores al terminar (con parches minimos como `new UnidadTrabajoDPI(ProyectoSesion.IdProyecto(Session) ?? 0)` en T6) — el proyecto de pruebas lo exige — coste: parches temporales retirados en T9.
- Ruling 3: T7 crea `Models\Clases\ProyectoOcupado.cs` con `Hay(int)=>false`; T8 sustituye el cuerpo — evita dependencia circular — coste: ninguno.
- Ruling 4: T7 no borra nada de `Views\Proyecto\` antiguo; usa nombres nuevos (Index.cshtml reemplaza al antiguo Index, DatosGenerales.cshtml es nuevo); T10 borra los restantes — coste: bajo.
- Ruling 5: Tarea 0 ejecutada por el controlador (solo copias). Snapshots por tarea en lugar de commits.

## Progreso
Task 0: complete (BD backup verificado; snapshot 0; SQL\DPI_definiciones_previas_2026-12-18.sql creado)
Task 1: review 1 -> spec ❌ (XACT_ABORT/savepoint impide verde), 2 Important (XACT_ABORT; aserciones P2 vacuas), 3 Minor
Task 1: minor (deferred): app.config sin bindingRedirect EF (añadir cuando un test lo necesite)
Task 1: fix round 1/5 despachada (implementador reanudado); pendiente re-review (FIX_BASE = estado de package task-1.diff)
Task 1: fix round 1/5 implementada; re-review pendiente (sln CRLF verificado ok contra snapshot 0)
Task 1: complete (snapshot 0..1, re-review ronda 1 clean; 1 minor diferido: test_aislamiento.sql:164-167 comprobacion duplicada; asumir Calc=3/4 un par por (A,B) a confirmar en T3)
Task 2: implementacion DONE_WITH_CONCERNS (script SQL\2026-12-18_proyectos.sql aplicado a la BD real DPI; datos descartados segun spec)
Ruling: idUsuario nvarchar(256) se mantiene — la spec manda copiar longitudes de DiAlma_Create.sql (256) y AspNetUsers.Id es nvarchar(128), compatible — coste si mal: ninguno (solo ancho de columna).
Ruling: defecto del test T1 (literal de fecha '2026-01-15' falla con idioma espanol): corregir via implementador T1 a '20260115'.
Task 1: fix round 2 (literal fecha '20260115' en test_aislamiento.sql, verificado: llega hasta errores de SP obsoletos); sin re-review dedicado (cambio de una linea), cubierto por revision final
Task 2: complete (snapshot 1..2, review clean, Approved; 0 Critical/Important)
Task 2: minor (deferred): comentario falso en SQL\2026-12-18_proyectos.sql l.81/98 sobre defaults valorRelFuerte/corrVentas/corrRelaciones (BD real: 0/1/1; spec: 63/30/100 via ParametrosPorDefecto en C#); rollback no probado por inyeccion de fallo; CREATE OR ALTER VIEW requiere SQL 2016 SP1+
Task 3: implementacion DONE (SQL\2026-12-18_proyectos_sp.sql, test_aislamiento verde, BULK INSERT probado); en revision
Task 3: complete (snapshot 2..3, review clean, Approved; 0 Critical/Important)
Task 3: minor (deferred): sp_IndicadoresTop20 sin fila Parametros deja pesos NULL (T7 debe garantizar fila de Parametros al crear proyecto; considerar THROW); sp_CopiarProyecto valida destino fuera de la transaccion (inocuo con procesos serializados) y copia ImportProgress (aceptado: describe el RowData copiado); test_aislamiento.sql no cubre ubicaciones/distancias ni rechazo 50013 de copia (probado ad hoc): decidir en revision final si ampliar test.
Task 4: implementacion DONE_WITH_CONCERNS (7/7 tests; Usuarios.edmx restaurado de snapshot 3 tras incidente PowerShell, verificado); en revision
Task 4: review 1 -> Approved con 1 Important (Views\Parametros\Index.cshtml usa Parametros.id inexistente) + minors (DPI.Tests.csproj espacio perdido; packages.config net48 heterogeneo; ContextoExponeProyecto trivial plan-mandated; Proyecto.cs indentacion T4)
Task 4: fix round 1/5 despachada; re-review pendiente. NOTA para T9: ParametrosController.Guardar/Index deben usar el idProyecto de SESION (el valor oculto de la vista no es de confianza); revisar vista Parametros/Index.cshtml tras ronda 1.
Task 4: minor (deferred): ver arriba (packages.config net48, test trivial plan-mandated, indentacion Proyecto.cs)
Task 4: fix round 1/5 aplicada (Parametros/Index.cshtml con idProyecto; verificado con aspnet_compiler en copia, control con model.id da CS1061; 7/7 tests). Sin re-review dedicado (2 lineas + control), cubierto por revision final. 
Task 4: complete (snapshot 3..4)
Hallazgo para T10: Views\Warehouse\Comparativa.cshtml (referencia vmComparativaDistancias) y ChartArrayBasic.cshtml (raiz, error de sintaxis) estan rotas fuera de T4; Comparativa esta comentada en menu/controlador -> T10 las elimina si no se usan (verificar).
Task 5: implementacion DONE_WITH_CONCERNS (15/15 tests; sin RED separado declarado); en revision
Task 5: complete (snapshot 4..5, review clean, Approved; 0 Critical/Important)
Task 5: minor (deferred): test Pertenece_ElPropio_SinConsultarBD sobrepromete el nombre; faltan tests de Pertenece(ajeno,u1) y Pertenece("", "u1") (cobertura BD en T7 Foco 1)
Task 6: implementacion DONE_WITH_CONCERNS (25/25 tests, sln compila). Para T8/T9: (a) WarehouseController tiene [SessionState(Disabled)] -> su Db usa proyecto 0: T9 debe resolverlo (leer idProyecto sin sesion: p.ej. SessionState ReadOnly, o parametro validado); (b) llamadas SQL directas sin @idProyecto: BackgroundService.cs:94,250, ArticuloController:199, RowDataController:221, WarehouseController:60, SqlConnection en clsIndicadores/clsIS_*; (c) GeneticAlgorithmService usa en background el Db del controlador (no Dispose). En revision.
Task 6: review 1 -> Needs fixes: 1 Important (Update/Delete(entity) sin acotar a proyecto: Parametros.Guardar permite sobrescribir otro proyecto) + minors (Added con idProyecto ajeno sobrescribe en silencio; Delete(id) ajeno lanza ArgumentNullException; Context publico sin filtro; faltan tests sesion null/sin idUsuario (diferido); BOM csproj pruebas (ruido))
Task 6: fix round 1/5 despachada (implementador reanudado); re-review pendiente. FIX_BASE = snapshot actual 6a
Task 6: fix round 1/5 implementada (Save() valida Modified/Deleted, Update/Delete desconectados comprueban clave en BD, menores; 31/31); re-review en curso. Nota T9: ParametrosController.Guardar debe actualizar la fila leida del proyecto (Update(param) lanza si idProyecto del form no es el activo)
Task 6: complete (snapshot 5..6, re-review ronda 1: todos ADDRESSED, sin roturas nuevas)
Task 6: para T8/T9 (diferidos): clsIndicadores.cs:48,76 TRUNCATE IndicadoresRelMixtas con SqlConnection directa borra TODOS los proyectos -> DELETE WHERE idProyecto (T8/T9); comentario inexacto en Views/Parametros/Index.cshtml:9,169 ("servidor usa siempre el proyecto de sesion": el servidor usa el idProyecto posteado pero lo valida): T9 debe hacer que Guardar use el idProyecto de sesion y corregir el comentario; Insert no valida FKs cross-proyecto (diferido a revision final); ExecuteStoreCommand/SqlQuery/CollectionFromSql publicos saltan el filtro (conocido); T9: [ProyectoActivo] debe refrescar Session["opMenu"]=MenuProyecto.Calcular(db) por peticion.
Task 7: implementacion DONE (49/49 tests, sln compila); en revision. Concerns: Cargar/Copiar/Eliminar sin antiforgery (como DiAlma/Dimodu); Session[opMenu] desfasado hasta T9
Task 7: review 1 -> Needs fixes: 1 Important (XSS almacenado: ActionMessage de Copiar concatena nombre sin HtmlEncode y formSubmit lo pinta como HTML) + minors (CSRF en Cargar/Copiar/Eliminar sin token: RECOMENDACION AL USUARIO, convencion Dimodu/DiAlma; log de excepcion en Copiar; .data vs .attr; codigo muerto habilitarOpcionesMenu; comentario inexacto DatosGenerales.cshtml)
Ruling: DPIController.Index sin opMenu se mantiene (ruling 6 de la dispatch T7).
Task 7: fix round 1/5 despachada; re-review pendiente
Task 7: fix round 1/5 aplicada (HtmlEncode en Copiar + test RED/GREEN, 4 minors; 50/50 tests). Sin re-review dedicado, cubierto por revision final.
Task 7: complete (snapshot 6..7)
Pendiente RECOMENDACION al usuario: antiforgery en Cargar/Copiar/Eliminar (convencion Dimodu/DiAlma no lo tiene; Eliminar es destructivo).
Ruling: WarehouseController [SessionState(Disabled)] -> [SessionState(SessionStateBehavior.ReadOnly)] (permite leer idProyecto sin bloquear la sesion; los endpoints de sondeo no escriben sesion). Se aplica en T8.
Task 8: implementacion DONE_WITH_CONCERNS (62/62 tests; sln compila). Hallazgos para el USUARIO (no tocar sin permiso): el login SQL `dpi` de Web.config NO tiene ADMINISTER BULK OPERATIONS -> sp_ImportarRowDataDesdeCSV falla desde la web ("No tiene permiso para utilizar la instruccion de carga masiva"); ya fallaba antes; arreglo: `GRANT ADMINISTER BULK OPERATIONS TO dpi` (cambio de permisos de servidor: preguntar). DPI.Tests\app.config usa Windows auth para la cadena ADO `DPI` en tests. T8 se adelanto a parte de T9 (SP con @idProyecto en Warehouse/Articulo, Index/Datos filtrados, IniciarImportacion ruta unica, UbicacionesXLS en memoria, borrado UploadRecordsToDataBase muerto). Cambio de comportamiento: importaciones ahora sincronas dentro del proceso en segundo plano.
Para T9: [ProyectoActivo] en controladores; ParametrosController (Guardar con idProyecto de sesion), .Take sobre qArticulo/qRowData, DPIController; bugs previos: ArticuloController.GetImportStatus NRE si status null; PlantillaController.ObtenerArchivo path traversal; clsIndicadores no libera unidad; opcional GestorProcesos.Quitar al eliminar proyecto. En revision T8.
Task 8: review 1 -> Needs fixes: 1 Important (GetImportStatus no propaga "Error: ..." -> spinner infinito; foco 4 invisible) + minors (RowData/Datos.cshtml sigue sondeando tras error; WriteToServer sincrono no cancelable; test ProyectoOcupado flaky; falta test liberacion plaza en StartOptimization; ...)
Task 8: minor (deferred): atomicidad Hay+Start entre servicios distintos y SP sincronos de actualizar tablas sin proteccion frente a proceso en curso; SP de RowData no transaccional (si falla queda RowData parcial y sin calculados); app.config de pruebas con Windows auth para cadena ADO DPI (revertir a `dpi` cuando se conceda GRANT BULK); ruido de fin de linea en DPI.csproj/DPI.Tests.csproj/Web.config
Task 8: fix round 1/5 despachada (adelanta NRE de GetImportStatus de T9); re-review pendiente
Task 8: fix round 1/5 implementada (67/67); re-review en curso
Task 8: complete (snapshot 7..8, re-review ronda 1: todos ADDRESSED). Pendiente RECOMENDACION/USUARIO: GRANT ADMINISTER BULK OPERATIONS TO dpi
Task 9: implementacion DONE_WITH_CONCERNS (83/83 tests; sln compila). Concerns: Eliminar Hay+Quitar no atomico (diferido T8); RelacionAnalyzer.ValorRelacionFuerte lista vacia lanzaba (arreglado solo ese caso); ObtenerArchivo sin uso y carpeta Plantillas inexistente (T10 puede borrarlo); Parametros.Guardar con antiforgery comentado originalmente (decision pendiente del usuario). En revision.
Task 9: complete (snapshot 8..9, review clean, Approved; 0 Critical/Important)
Task 9: minor -> T10: PlantillaController abstract o eliminar ObtenerArchivo (endpoint /Plantilla/ObtenerArchivo sin [ProyectoActivo], sin uso); endurecer ProyectoSesion.IdUsuario: si autenticado y Session[idUsuario] != GetUserId(), preferir el principal y re-guardar si sesion escribible (con test); "texto/plano" MIME invalido (desaparece al borrar ObtenerArchivo).
Task 9: minor (diferido): sesion ReadOnly en rechazo deja menu con proyecto obsoleto hasta siguiente peticion escribible (presentacion), falta test de rechazo con sesion ReadOnly; Indicadores_EsDesechable solo por reflexion; numeros de linea de informe desfasados.
Task 10: implementacion DONE_WITH_CONCERNS (84/84; MvcBuildViews=true OK). Concerns: _bak_accesos\Web.config rompe MvcBuildViews (copia del usuario, se renombro temporalmente y se restauro); T10 añadio <compilation><buildProviders><remove extension=.edmx/> a Web.config (original en scratchpad Web.config.orig) -> evaluar en revision; sin principal autenticado ProyectoSesion mantiene sesion (decision documentada). En revision.
Ruling T10: revertido <buildProviders><remove .edmx/> de Web.config (cambio no solicitado; web funcionaba sin el; MvcBuildViews=true queda documentado: requiere sacar DPI\_bak_accesos\Web.config y ese buildProvider)
Task 10: review 1 -> Needs fixes: 1 Important (AccountController.cs y Global.asax.cs CRLF->LF; ruido en Web.config e Index.cshtml) + minors. fix round 1/5 despachada (CRLF, borrar Scripts\Dimedonde/DimPasi sin referencias, verificar entradas Views\Account en csproj: mi insercion manual del inicio de sesion probablemente fallo). Re-review pendiente.
Task 10: fix round 1/5 aplicada (CRLF restaurado verificado por el controlador; csproj Views\Account corregido). Sin re-review dedicado (mecanico, verificado), cubierto por revision final.
Task 10: complete (snapshot 9..10)
Task 11 (parte automatica): test_aislamiento OK; scripts idempotentes x2 con exit 0; BD sin filas; build y tests ejecutados por el controlador
Revision final: Ready WITH FIXES. 0 Critical. 2 Important: (1) OptimizationStatus/Pause/Resume ignoran id y Ubicar.cshtml usa localStorage global `optimizationId` -> pestañas de proyectos distintos se confunden (aislamiento OK en BD, fallo de UX/control); (2) script de migracion vacia tablas sin salvaguarda ni guia de despliegue. Minors a corregir: comentario falso defaults (proyectos.sql:95); login no cierra proyecto de sesion anterior; XSS .html en Ubicar.cshtml:305 y Articulo/Index.cshtml:194; rutaArchivo nvarchar(255)->400; API publica sin uso que salta filtro (SqlQuery/CollectionFromSql/ExecuteStoreCommand); limpieza de ficheros huerfanos en Application_Start. Diferidos informados al usuario: GRANT BULK al login dpi; antiforgery acciones JSON Proyecto y Parametros/Guardar; SP RowData no transaccional; app.config pruebas Windows auth; _bak_accesos\Web.config rompe MvcBuildViews; SQL 2016 SP1+ (CREATE OR ALTER); rollback = restaurar DPI_previo_proyectos.bak.
Final: fix wave unica despachada.
Final: fix wave aplicada (91/91 tests; migracion probada en BD temporal; :setvar no sirve con -v: resuelto con session_context; guardas extra en ActualizarBD y OptimizationStatus; XSS tambien en RowData/Index; DPI-common.js dialogos content:message pinta HTML: NO revisado). Re-review acotada pendiente.

=== Nueva serie: correccion de defectos de importaciones (spec docs\superpowers\specs\2026-12-23-correccion-importaciones.md) ===
Instantanea base: 11. Tareas A (esquema), B (RowData C#), C (Maestro), D (menores), E (manual). Revision por tarea.
Serie importaciones: Tarea A hecha (columnas RowData a 50; script 2026-12-23_ajustes_importacion.sql aplicado a BD real). Tarea B implementada (RowDataCsv.cs, IS_RowData en C# todo-o-nada; 161/161 tests; 1M filas en 45 s); en revision. Notas para E: 01-01-2023/01.01.2023/fecha con hora son error; ';' final = 5 columnas error; comillas se leen; texto progreso 'En progreso (validando el archivo|importando): N% completado'.
Tarea B: review 1 -> Needs fixes: Important (digitos Unicode en fecha -> excepcion sin linea; FK_RowData_Proyecto/FK_Articulo_Proyecto quedan is_not_trusted por SqlBulkCopy sin CheckConstraints) + Important 3 bloqueos (RowData transaccion unica puede escalar a bloqueo de tabla ~45 s/millon de filas y bloquear otros proyectos; sin RCSI).
Ruling: bloqueos entre proyectos en importacion grande de RowData: se ACEPTA el riesgo y se documenta (LEEME_despliegue: recomendacion READ_COMMITTED_SNAPSHOT en ventana de mantenimiento, sin ejecutar) — coste si mal: timeouts en otros proyectos durante importaciones >~700.000 filas; mitigacion barata futura: RCSI o staging.
Ruling: columnas sobrantes VACIAS al final del CSV (';' final de Excel) se toleran; con contenido -> error.
Tarea B: fix round 1/5 despachada.
Para E: minors a documentar: fichero casi-UTF-8 -> se lee entero como Windows-1252 (mojibake silencioso); caracteres fuera de 1252 se guardan como '?'; salto de linea dentro de comillas parte la linea; lineas enormes sin saltos cargan entera.
Para C: SqlBulkCopy del maestro con CheckConstraints.
Tarea B: fix round 1 aplicada (169/169; FKs confiables; sin re-review dedicado: correcciones verificadas con RED/GREEN). Tarea C implementada (MaestroExcel.cs, 198/198); en revision. Concerns C: SixLabors.Fonts.dll se pierde en DPI.Tests\bin tras Rebuild (referenciarla); codigos decimales dependen de la cultura del hilo.
Tarea C: review 1 -> Approved (0 Critical/Important). Minors a corregir (despachados junto con la Tarea D): SixLabors.Fonts referencia en DPI.Tests.csproj; columnas repetidas = error; singular en avisos; pruebas de varios lotes (10.001), cancelacion del maestro, celdas de error/.xls; borrar codigo muerto en ArticuloController.
Ruling: codigos decimales (2,5) dependen de la cultura del hilo (es-ES fijo en Web.config): se mantiene y se documenta; peso en texto con coma se sigue rechazando con mensaje claro; hojas ocultas se importan como las visibles (se documenta).
Para E (manual): hojas ocultas se importan; celdas de error (#N/A) = vacias; codigos decimales con coma segun cultura; avisos; fichero casi-UTF-8; caracteres fuera de Windows-1252 -> '?'; campo con salto de linea entre comillas; ';' final tolerado; fechas con '-' '.' u hora = error; comillas se leen.
Tarea D despachada junto con fix de C (tabIndicadores, RenderTableRows AllowGet, UbicacionesXLS error HTTP, aviso de descartes en Actualizar).
Fix C + Tarea D implementadas (214/214; Rebuild limpio OK). Concerns: celdas de error de Excel = vacias (ExcelDataReader 3.6); prueba de cancelacion del maestro dependiente del tiempo; maestro.xls en DPI.Tests\Datos con metadatos de autor Office de esta maquina; WarehouseController.cs finales mixtos preexistentes. En revision (Tarea D).
Tarea E hecha (219/219; manual actualizado; corregido defecto propio '<th scope=col ead>' en 12 paginas, vigilado por prueba). Fix round 2 de C aplicado (216/216; pruebas de cancelacion deterministas con gancho TrasLote; maestro.xls sin nombre del autor). Pendiente: revision final de la serie.
Revision final serie importaciones: Ready WITH FIXES (0 Critical). Defectos de origen: todos corregidos salvo R2b (sin cabecera se pierde la 1.a linea: decision de spec, documentado) y codigo decimal con coma segun cultura (decidido).
Ruling: reimportar RowData con exito pondra a 0 Articulo.ventas/ordenes/ubicacion del proyecto dentro de la misma transaccion (para que el menu y Resultados sean coherentes con 'los datos calculados se borran'); coste si mal: se pierden ubicaciones ya calculadas al reimportar RowData (es lo que el manual ya prometia).
Ruling: RowData recorta espacios de pedido y codProd (coherente con el maestro); coste si mal: cambio menor de cruce con espacios.
Ruling: el CSV temporal pasa de Content\Files a App_Data\Importaciones (no se sirve como estatico).
Ruling: topes: linea de CSV <= 64 KB (error 'Linea N: demasiado larga'); maestro <= 50 MB.
Ruling: CSRF en Importar/Detener y acciones JSON de Proyecto: se INFORMA al usuario, no se cambia (decision previa).
Final wave de la serie despachada.
