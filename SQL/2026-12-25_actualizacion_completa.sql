/* ============================================================================
   DPI: marcador de "actualizacion de las tablas completada" (2026-12-25).
   - Nueva columna dbo.Proyecto.actualizacionCompleta bit NOT NULL DEFAULT 0
     (restriccion DF_Proyecto_actualizacionCompleta).
   - La aplicacion la pone a 0 al empezar cualquiera de los 4 pasos de
     "Actualizar" y al reimportar con exito el maestro o el RowData, y a 1 solo
     cuando el paso 4 (Actualizar Indicadores) termina bien. El menu habilita
     "Datos Calculados" y "Algoritmo de Ubicacion" (nivel 2) solo con el
     marcador a 1 (antes bastaba con que hubiera filas en
     CalcIncidenciaConjunta, que deja el paso 3 aunque falle el paso 4).
   - Al crear la columna, los proyectos que YA tienen filas en
     CalcIncidenciaConjunta quedan con 1 (conservan el nivel de menu que tenian);
     el resto con 0. Si la columna ya existe no se toca ningun dato
     (idempotente).
   - Transaccional (XACT_ABORT + TRY/CATCH).
   Uso:
     sqlcmd -S <servidor> -E -C -d DPI -b -i 2026-12-25_actualizacion_completa.sql
   ============================================================================ */
SET XACT_ABORT ON;
SET NOCOUNT ON;

BEGIN TRY
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.Proyecto', N'actualizacionCompleta') IS NULL
BEGIN
    ALTER TABLE dbo.Proyecto
        ADD actualizacionCompleta bit NOT NULL
            CONSTRAINT DF_Proyecto_actualizacionCompleta DEFAULT (0);

    -- La columna no existe al compilar el lote: la actualizacion va en SQL dinamico.
    EXEC sys.sp_executesql N'
        UPDATE p SET actualizacionCompleta = 1
        FROM dbo.Proyecto p
        WHERE EXISTS (SELECT 1 FROM dbo.CalcIncidenciaConjunta c WHERE c.idProyecto = p.idProyecto);';
    PRINT N'Columna Proyecto.actualizacionCompleta creada (1 en los proyectos con relaciones calculadas).';
END
ELSE
    PRINT N'La columna Proyecto.actualizacionCompleta ya existe: sin cambios.';

-- Comprobacion final: bit NOT NULL con su valor por defecto.
IF NOT EXISTS (SELECT 1 FROM sys.columns c
               JOIN sys.default_constraints d ON d.parent_object_id = c.object_id AND d.parent_column_id = c.column_id
               WHERE c.object_id = OBJECT_ID(N'dbo.Proyecto') AND c.name = N'actualizacionCompleta'
                 AND TYPE_NAME(c.user_type_id) = N'bit' AND c.is_nullable = 0)
    THROW 50001, N'Proyecto.actualizacionCompleta deberia ser bit NOT NULL con valor por defecto tras el script.', 1;

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
