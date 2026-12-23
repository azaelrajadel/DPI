# Informe Tarea 5
Creados DPI/Servicios/{UsuariosDeLaEmpresa,ParametrosPorDefecto,MenuProyecto}.cs (registrados en DPI.csproj, UTF-8 BOM) y DPI.Tests/ServiciosTests.cs (registrado en DPI.Tests.csproj, 8 tests).
Ruling aplicado: MenuProyecto solo tiene Nivel (sin Calcular, sin su test).
UsuariosDeLaEmpresa copiada de Dimodu (namespace DPI.Servicios); `(int?)u.idEmpresa` se mantiene valido con int NOT NULL.
Nota TDD: los tests y las clases se escribieron en el mismo paso; no se ejecuto una pasada RED separada (habria sido error de compilacion por tipos inexistentes).
MSBuild DPI.sln: sin errores (solo warnings CS0168 previos). vstest: 15/15 correctas (7 existentes + 8 nuevas).
