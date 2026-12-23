# Reglas comunes para implementadores (proyecto DPI por proyectos)

Entorno: Windows, Git Bash o PowerShell. NO hay git: no hagas commit; el controlador toma instantaneas.
- MSBuild: "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe"  (compilar: `MSBuild D:\DESARROLLO\DPI\DPI\DPI.csproj -nologo -v:m`, y D:\DESARROLLO\DPI\DPI.sln)
- vstest: "C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TestWindow\vstest.console.exe" D:\DESARROLLO\DPI\DPI.Tests\bin\Debug\DPI.Tests.dll
- SQL: `sqlcmd -S localhost -E -C -d DPI -b -i <fichero>` (autenticacion Windows). Prueba de aislamiento: D:\DESARROLLO\DPI\SQL\tests\test_aislamiento.sql
- No hay Python. Los .cs existentes son UTF-8 con BOM; respeta el estilo del archivo que editas. Los .sql nuevos en UTF-8.
- IIS Express del usuario esta en marcha en el puerto 53469 (no lo detengas ni lo toques). Los cambios de BD pueden dejar la web del usuario rota hasta completar las tareas: es esperado.
- Backups ya hechos (BD: D:\Copia_Seguridad\DPI_previo_proyectos.bak; fuentes: snapshots en D:\Copia_Seguridad\DPI_snap\). Las definiciones previas de SP/vistas estan en D:\DESARROLLO\DPI\SQL\DPI_definiciones_previas_2026-12-18.sql.
- Tu brief contiene las restricciones globales y el texto de la tarea con los valores exactos. La spec (autoridad) esta en D:\DESARROLLO\DPI\docs\superpowers\specs\2026-12-18-dpi-proyectos-design.md.
- NUNCA despaches subagentes (ni ayudantes ni revisores): la revision la hace el controlador. Haz todo tu mismo.
- Si hay algo no claro o que requiera decisiones de arquitectura, para y responde NEEDS_CONTEXT/BLOCKED con lo concreto.
- Autorrevision antes de informar: completitud, calidad, disciplina (YAGNI), pruebas (salida limpia).
- Informe completo en el fichero indicado (que hiciste, comandos y salida relevante -RED y GREEN si hay TDD-, archivos tocados, autorrevision, dudas). Respuesta final: SOLO Status (DONE|DONE_WITH_CONCERNS|BLOCKED|NEEDS_CONTEXT), archivos, resumen de pruebas en una linea, preocupaciones, ruta del informe (menos de 15 lineas).
- Si te reanudan con hallazgos de revision: corrige, reejecuta las pruebas que cubren lo cambiado y AÑADE "Fix round N" al mismo informe (cambios, comando, salida).
