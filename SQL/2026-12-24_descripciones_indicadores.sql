/* ============================================================================
   DPI: descripciones de los indicadores con la misma longitud que Articulo
   (2026-12-24).
   - IndicadoresTop20.descripcion, IndicadoresRelMixtas.descripcionA y
     IndicadoresRelMixtas.descripcionB pasan de varchar(50) a varchar(100),
     igual que Articulo.descripcion, de donde se copian. Con descripciones de
     51 a 100 caracteres el paso 4 de "Actualizar" (Actualizar Indicadores)
     fallaba ("Los datos de cadena o binarios se truncarian" en
     sp_IndicadoresTop20, o la validacion de EF al guardar las relaciones
     mixtas).
   - Solo ensancha: si la columna ya tiene 100 o mas no la toca (idempotente).
   - Conserva NOT NULL y la collation actual de cada columna. No toca datos.
   - No hay indices, vistas con SCHEMABINDING ni restricciones sobre estas
     columnas (solo las claves primarias por id, que no se tocan).
   - Transaccional (XACT_ABORT + TRY/CATCH).
   Uso:
     sqlcmd -S <servidor> -E -C -d DPI -b -i 2026-12-24_descripciones_indicadores.sql
   ============================================================================ */
SET XACT_ABORT ON;
SET NOCOUNT ON;

BEGIN TRY
BEGIN TRANSACTION;

DECLARE @tabla SYSNAME, @columna SYSNAME, @collation SYSNAME, @sql NVARCHAR(MAX);
DECLARE @cambios INT = 0;

DECLARE c CURSOR LOCAL FAST_FORWARD FOR
    SELECT OBJECT_NAME(c.object_id), c.name, c.collation_name
    FROM sys.columns c
    WHERE ((c.object_id = OBJECT_ID(N'dbo.IndicadoresTop20') AND c.name = N'descripcion')
        OR (c.object_id = OBJECT_ID(N'dbo.IndicadoresRelMixtas') AND c.name IN (N'descripcionA', N'descripcionB')))
      AND TYPE_NAME(c.user_type_id) = N'varchar'
      AND c.max_length <> -1          -- varchar(max) ya es mas ancha
      AND c.max_length < 100;

OPEN c;
FETCH NEXT FROM c INTO @tabla, @columna, @collation;
WHILE @@FETCH_STATUS = 0
BEGIN
    -- Se especifica la collation actual para que el ALTER no la cambie a la de la BD.
    SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@tabla) + N' ALTER COLUMN ' + QUOTENAME(@columna)
             + N' varchar(100) COLLATE ' + @collation + N' NOT NULL;';
    EXEC sys.sp_executesql @sql;
    PRINT @tabla + N'.' + @columna + N' ensanchada a varchar(100) (collation ' + @collation + N').';
    SET @cambios += 1;
    FETCH NEXT FROM c INTO @tabla, @columna, @collation;
END
CLOSE c;
DEALLOCATE c;

IF @cambios = 0
    PRINT N'Las descripciones de IndicadoresTop20 e IndicadoresRelMixtas ya son varchar(100): sin cambios.';

-- Comprobacion final: las tres columnas deben ser varchar(100) (o mas) NOT NULL.
IF (SELECT COUNT(*) FROM sys.columns c
    WHERE ((c.object_id = OBJECT_ID(N'dbo.IndicadoresTop20') AND c.name = N'descripcion')
        OR (c.object_id = OBJECT_ID(N'dbo.IndicadoresRelMixtas') AND c.name IN (N'descripcionA', N'descripcionB')))
      AND TYPE_NAME(c.user_type_id) = N'varchar'
      AND (c.max_length >= 100 OR c.max_length = -1) AND c.is_nullable = 0) <> 3
    THROW 50001, N'IndicadoresTop20.descripcion e IndicadoresRelMixtas.descripcionA/B deberian ser varchar(100) NOT NULL tras el script.', 1;

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
