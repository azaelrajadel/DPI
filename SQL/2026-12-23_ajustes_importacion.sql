/* ============================================================================
   DPI: ajustes de esquema para la correccion de las importaciones (2026-12-23).
   - RowData.pedido y RowData.codProd pasan de varchar(10) a varchar(50), igual
     que Articulo.codigo y Pedido.codigo (sin limites ocultos al importar).
   - Solo ensancha: si la columna ya tiene 50 o mas no la toca (idempotente).
   - Conserva NOT NULL y la collation actual de cada columna.
   - No toca datos. No hay indices ni estadisticas de usuario sobre estas
     columnas (solo estadisticas automaticas, que no impiden el ALTER) ni vistas
     con SCHEMABINDING; las vistas que las usan (qRowData, vPedidos) se
     refrescan con sp_refreshview para que sus metadatos reflejen varchar(50).
   - Vuelve a validar (WITH CHECK CHECK CONSTRAINT) las claves externas hacia
     Proyecto/Articulo que esten como no de confianza (is_not_trusted = 1);
     las de confianza no se tocan (idempotente).
   - Transaccional (XACT_ABORT + TRY/CATCH).
   Uso:
     sqlcmd -S <servidor> -E -C -d DPI -b -i 2026-12-23_ajustes_importacion.sql
   ============================================================================ */
SET XACT_ABORT ON;
SET NOCOUNT ON;

BEGIN TRY
BEGIN TRANSACTION;

DECLARE @columna SYSNAME, @collation SYSNAME, @sql NVARCHAR(MAX);
DECLARE @cambios INT = 0;

DECLARE c CURSOR LOCAL FAST_FORWARD FOR
    SELECT c.name, c.collation_name
    FROM sys.columns c
    WHERE c.object_id = OBJECT_ID(N'dbo.RowData')
      AND c.name IN (N'pedido', N'codProd')
      AND TYPE_NAME(c.user_type_id) = N'varchar'
      AND c.max_length <> -1          -- varchar(max) ya es mas ancha
      AND c.max_length < 50;

OPEN c;
FETCH NEXT FROM c INTO @columna, @collation;
WHILE @@FETCH_STATUS = 0
BEGIN
    -- Se especifica la collation actual para que el ALTER no la cambie a la de la BD.
    SET @sql = N'ALTER TABLE dbo.RowData ALTER COLUMN ' + QUOTENAME(@columna)
             + N' varchar(50) COLLATE ' + @collation + N' NOT NULL;';
    EXEC sys.sp_executesql @sql;
    PRINT N'RowData.' + @columna + N' ensanchada a varchar(50) (collation ' + @collation + N').';
    SET @cambios += 1;
    FETCH NEXT FROM c INTO @columna, @collation;
END
CLOSE c;
DEALLOCATE c;

-- Refresca los metadatos de las vistas que leen RowData (no tienen SCHEMABINDING).
IF @cambios > 0
BEGIN
    IF OBJECT_ID(N'dbo.qRowData', N'V') IS NOT NULL EXEC sys.sp_refreshview N'dbo.qRowData';
    IF OBJECT_ID(N'dbo.vPedidos', N'V') IS NOT NULL EXEC sys.sp_refreshview N'dbo.vPedidos';
END
ELSE
    PRINT N'RowData.pedido y RowData.codProd ya son varchar(50): sin cambios.';

-- Comprobacion final: ambas columnas deben ser varchar(50) NOT NULL.
IF (SELECT COUNT(*) FROM sys.columns c
    WHERE c.object_id = OBJECT_ID(N'dbo.RowData')
      AND c.name IN (N'pedido', N'codProd')
      AND TYPE_NAME(c.user_type_id) = N'varchar'
      AND c.max_length >= 50 AND c.is_nullable = 0) <> 2
    THROW 50001, N'RowData.pedido y RowData.codProd deberian ser varchar(50) NOT NULL tras el script.', 1;

-- FKs de las tablas de datos hacia Proyecto/Articulo que hayan quedado "no de confianza" (is_not_trusted = 1):
-- las cargas con SqlBulkCopy sin CheckConstraints no las comprueban. Se vuelven a validar (WITH CHECK) solo las que
-- lo necesitan; las de confianza y las deshabilitadas no se tocan. Si hubiera filas huerfanas, el ALTER falla y
-- todo el script se deshace.
DECLARE @tabla SYSNAME, @fk SYSNAME;
DECLARE f CURSOR LOCAL FAST_FORWARD FOR
    SELECT OBJECT_NAME(fk.parent_object_id), fk.name
    FROM sys.foreign_keys fk
    WHERE fk.is_not_trusted = 1
      AND fk.is_disabled = 0
      AND OBJECT_SCHEMA_NAME(fk.parent_object_id) = N'dbo'
      AND fk.referenced_object_id IN (OBJECT_ID(N'dbo.Proyecto'), OBJECT_ID(N'dbo.Articulo'));
OPEN f;
FETCH NEXT FROM f INTO @tabla, @fk;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@tabla) + N' WITH CHECK CHECK CONSTRAINT ' + QUOTENAME(@fk) + N';';
    EXEC sys.sp_executesql @sql;
    PRINT N'FK ' + @fk + N' (' + @tabla + N') validada: vuelve a ser de confianza.';
    FETCH NEXT FROM f INTO @tabla, @fk;
END
CLOSE f;
DEALLOCATE f;

IF EXISTS (SELECT 1 FROM sys.foreign_keys fk
           WHERE fk.is_not_trusted = 1 AND fk.is_disabled = 0
             AND fk.referenced_object_id IN (OBJECT_ID(N'dbo.Proyecto'), OBJECT_ID(N'dbo.Articulo')))
    THROW 50002, N'Quedan claves externas hacia Proyecto/Articulo que no son de confianza.', 1;

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
