-- Definiciones previas a la migracion por proyectos (referencia, NO ejecutar). Volcado 2026-12-18 de la BD DPI

-- ============ qArticulo

CREATE VIEW dbo.vArticulo
AS
SELECT TOP (12) id, codigo, descripcion, peso, ventas, ordenes, ubicacion
FROM   dbo.Articulo

-- ============ qRowData

CREATE VIEW dbo.vRowData
AS
SELECT TOP (5) linea, pedido, codProd, fecha, cantidad
FROM   dbo.RowData

-- ============ vPedidos

CREATE VIEW dbo.vPedidos
AS
SELECT dbo.RowData.pedido AS codigo, dbo.RowData.fecha, dbo.Articulo.id AS idArticulo, dbo.RowData.cantidad
FROM   dbo.Articulo INNER JOIN
             dbo.RowData ON dbo.Articulo.codigo = dbo.RowData.codProd

-- ============ sp_ActualizarDistanciaIndicadoresRelMixtas

CREATE PROCEDURE dbo.sp_ActualizarDistanciaIndicadoresRelMixtas
AS
BEGIN
    UPDATE irm
    SET distancia = ABS(a.ubicacion - b.ubicacion)
    FROM dbo.IndicadoresRelMixtas irm
    INNER JOIN dbo.Articulo a ON irm.idArticuloA = a.id
    INNER JOIN dbo.Articulo b ON irm.idArticuloB = b.id;
END

-- ============ sp_ActualizarUbicaciones

CREATE PROCEDURE [dbo].[sp_ActualizarUbicaciones]
@UltimaUbicacion INT
AS
BEGIN
    SET NOCOUNT ON;
    -- Actualizar las ubicaciones de los artículos que no tienen ventas ni órdenes
    WITH Articulos AS (
        SELECT id, ROW_NUMBER() OVER (ORDER BY id) AS RowNum
        FROM Articulo
        WHERE ventas <= 0 OR ordenes <= 0
    )
    UPDATE a
    SET a.ubicacion = @UltimaUbicacion + ar.RowNum
    FROM Articulo a
    INNER JOIN Articulos ar ON a.id = ar.id;
	EXECUTE [dbo].[sp_ActualizarDistanciaIndicadoresRelMixtas] 
END;

-- ============ sp_ActualizarVentasYPedidos

-- =============================================
-- Author:		<Author,,Name>
-- Create date: <Create Date,,>
-- Description:	<Description,,>
-- =============================================
CREATE PROCEDURE [dbo].[sp_ActualizarVentasYPedidos] 
	
AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Actualizar ventas y ordenes
        UPDATE A
        SET A.ventas = ISNULL(P.TotalVentas, 0),
            A.ordenes = ISNULL(P.TotalOrdenes, 0)
        FROM dbo.Articulo A
        LEFT JOIN (
            SELECT 
                idArticulo,
                SUM(cantidad) AS TotalVentas,
                COUNT(DISTINCT codigo) AS TotalOrdenes
            FROM dbo.Pedido
            GROUP BY idArticulo
        ) P ON A.id = P.idArticulo;
		--EXECUTE sp_RelacionarProductos
        COMMIT TRANSACTION;
        PRINT 'Actualización completada con éxito.';
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        
        PRINT 'Error durante la actualización: ' + ERROR_MESSAGE();
        THROW;
    END CATCH
END

-- ============ sp_ImportarRowDataDesdeCSV

CREATE PROCEDURE [dbo].[sp_ImportarRowDataDesdeCSV]
    @rutaArchivo nvarchar(255),
	@formatoArchivo nvarchar(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    -- Configurar nivel de aislamiento
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
	UPDATE ImportProgress SET Progress = 0, totalLineas = 0;
	TRUNCATE TABLE RowData
    DECLARE @ErrorMessage NVARCHAR(MAX);
    DECLARE @Success BIT = 1;
    
        
        -- Contar las filas del archivo CSV
        DECLARE @TotalRows INT;
        DECLARE @sql nvarchar(max);
        SET @sql = N'
            SELECT @TotalRows = COUNT(*)
            FROM OPENROWSET(
                BULK ''' + @rutaArchivo + ''',
                FORMATFILE = ''' + @formatoArchivo + '''
            ) AS ImportedData;
        ';
        EXEC sp_executesql @sql, N'@TotalRows INT OUTPUT', @TotalRows = @TotalRows OUTPUT;
        -- Crear tabla temporal para los datos importados
        CREATE TABLE #TempData (
            fecha nvarchar(50),
            pedido nvarchar(50),
            codProd nvarchar(50),
            cantidad nvarchar(50)
        );
        -- Variables para manejar los lotes
        DECLARE @BatchSize INT = 10000; -- Tamaño del lote (ajústalo según tus necesidades)
        DECLARE @CurrentRow INT = 2; -- Comienza desde la segunda fila
        DECLARE @BatchNumber INT = 1; -- Número del lote
        WHILE @CurrentRow <= @TotalRows
        BEGIN
            -- Crear comando SQL dinámico para importar por lotes
            SET @sql = N'
                BULK INSERT #TempData
                FROM ''' + @rutaArchivo + '''
                WITH (
                    FIELDTERMINATOR = '';'',
                    ROWTERMINATOR = ''\n'',
                    FIRSTROW = ' + CONVERT(nvarchar, @CurrentRow) + ',
                    LASTROW = ' + CONVERT(nvarchar, @CurrentRow + @BatchSize - 1) + '
                );
            ';
            -- Ejecutar comando SQL dinámico
            EXEC sp_executesql @sql;
            -- Insertar en la tabla final con conversión de fechas
            INSERT INTO RowData (fecha, pedido, codProd, cantidad)
            SELECT 
                CONVERT(date, fecha, 103), -- 103 es el estilo para DD/MM/YYYY
                pedido,
                --codProd,
				CONVERT(nvarchar(50), codProd), 
                cantidad
            FROM #TempData;
            -- Eliminar los datos de la tabla temporal para el próximo lote
            TRUNCATE TABLE #TempData;
            -- Actualizar progreso
            SET @CurrentRow = @CurrentRow + @BatchSize;
            UPDATE ImportProgress SET Progress = (@CurrentRow * 100) / @TotalRows;
            -- Incrementar el número del lote
            SET @BatchNumber = @BatchNumber + 1;
           
        END;
    -- Registrar finalización
        UPDATE ImportProgress SET Progress = 100, totalLineas = @TotalRows - 1;
END;

-- ============ sp_IndicadoresTop20

CREATE PROCEDURE [dbo].[sp_IndicadoresTop20]
AS
BEGIN
    TRUNCATE TABLE dbo.IndicadoresTop20;
    DECLARE @TotalFilas INT,
            @FilasTop20 INT,
            @porVentas DECIMAL(18,2),
            @porPedidos DECIMAL(18,2), 
            @porPeso DECIMAL(18,2);
    -- Obtener parámetros de ponderación
    SELECT TOP 1 
        @porVentas = porVentas,
        @porPedidos = porPedidos,
        @porPeso = porPeso
    FROM dbo.Parametros;
    -- Calcular total de artículos válidos
    SELECT @TotalFilas = COUNT(*) 
    FROM dbo.Articulo 
    WHERE ventas > 0 AND ordenes > 0;
    SET @FilasTop20 = CAST(@TotalFilas * 0.20 AS INT);
    -- Insertar con ponderación
    INSERT INTO dbo.IndicadoresTop20 (id, descripcion, ventas)
    SELECT TOP (@FilasTop20) 
        id, 
        descripcion, 
        ventas
    FROM (
        SELECT 
            id,
            descripcion,
            ventas,
            ROW_NUMBER() OVER (
                ORDER BY 
                    (ventas * @porVentas + 
                     ordenes * @porPedidos + 
                     peso * @porPeso) DESC
            ) AS ubicacion
        FROM dbo.Articulo
        WHERE ventas > 0 AND ordenes > 0
    ) AS subconsulta
    ORDER BY ubicacion;
END

-- ============ sp_RelacionarProductos

CREATE PROCEDURE [dbo].[sp_RelacionarProductos]
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Eliminar todos los registros existentes
        TRUNCATE TABLE CalcIncidenciaConjunta;
        -- Insertar nuevos registros
        INSERT INTO CalcIncidenciaConjunta (idArticuloA, idArticuloB, cantidad)
        SELECT 
            t1.idArticulo AS idArticuloA,
            t2.idArticulo AS idArticuloB,
            COUNT(*) AS cantidad
        FROM 
            Pedido t1
        INNER JOIN 
            Pedido t2 ON t1.codigo = t2.codigo
        WHERE 
            t1.idArticulo < t2.idArticulo
        GROUP BY 
            t1.idArticulo, t2.idArticulo;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        
        -- Opcionalmente, registrar el error o relanzarlo
        THROW;
    END CATCH
END

-- ============ TransfRowDataToPedidos

-- =============================================
-- Author:		<Author,,Name>
-- Create date: <Create Date,,>
-- Description:	<Description,,>
-- =============================================
CREATE PROCEDURE [dbo].[TransfRowDataToPedidos] 
	-- Add the parameters for the stored procedure here
	
AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;
	TRUNCATE TABLE [dbo].[Pedido]
	INSERT INTO [dbo].[Pedido]
           ([codigo]
           ,[fecha]
           ,[idArticulo]
           ,[cantidad])
		SELECT [codigo]
			  ,[fecha]
			  ,[idArticulo]
			  ,SUM([cantidad])
		  FROM [dbo].[vPedidos]
		  GROUP BY  [codigo]
			  ,[fecha]
			  ,[idArticulo]
	--EXECUTE sp_ActualizarVentasYPedidos
     
END
