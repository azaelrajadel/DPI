/* ============================================================================
   DPI por proyectos: procedimientos almacenados acotados por @idProyecto.
   - Reescribe los 7 SP existentes conservando su logica (ver
     DPI_definiciones_previas_2026-12-18.sql) y acotando por @idProyecto:
     TRUNCATE -> DELETE ... WHERE idProyecto; cada UPDATE/DELETE/INSERT..SELECT
     filtra por proyecto en todas las tablas que intervienen.
   - Nuevos: sp_CopiarProyecto, sp_EliminarProyecto.
   - Todo CREATE OR ALTER: idempotente (se puede ejecutar varias veces).
   Requiere: 2026-12-18_proyectos.sql aplicado.
   Uso: sqlcmd -S localhost -E -C -d DPI -b -i 2026-12-18_proyectos_sp.sql
   ============================================================================ */
SET NOCOUNT ON;
GO

-- ============ sp_ActualizarDistanciaIndicadoresRelMixtas
CREATE OR ALTER PROCEDURE dbo.sp_ActualizarDistanciaIndicadoresRelMixtas
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE irm
    SET distancia = ABS(a.ubicacion - b.ubicacion)
    FROM dbo.IndicadoresRelMixtas irm
    INNER JOIN dbo.Articulo a ON irm.idArticuloA = a.id AND a.idProyecto = @idProyecto
    INNER JOIN dbo.Articulo b ON irm.idArticuloB = b.id AND b.idProyecto = @idProyecto
    WHERE irm.idProyecto = @idProyecto;
END
GO

-- ============ sp_ActualizarUbicaciones
CREATE OR ALTER PROCEDURE dbo.sp_ActualizarUbicaciones
    @idProyecto int,
    @UltimaUbicacion int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Actualizar las ubicaciones de los articulos del proyecto que no tienen ventas ni ordenes
        WITH Articulos AS (
            SELECT id, ROW_NUMBER() OVER (ORDER BY id) AS RowNum
            FROM dbo.Articulo
            WHERE idProyecto = @idProyecto
              AND (ventas <= 0 OR ordenes <= 0)
        )
        UPDATE a
        SET a.ubicacion = @UltimaUbicacion + ar.RowNum
        FROM dbo.Articulo a
        INNER JOIN Articulos ar ON a.id = ar.id
        WHERE a.idProyecto = @idProyecto;

        EXECUTE dbo.sp_ActualizarDistanciaIndicadoresRelMixtas @idProyecto = @idProyecto;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============ sp_ActualizarVentasYPedidos
CREATE OR ALTER PROCEDURE dbo.sp_ActualizarVentasYPedidos
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Actualizar ventas y ordenes (solo articulos y pedidos del proyecto)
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
            WHERE idProyecto = @idProyecto
            GROUP BY idArticulo
        ) P ON A.id = P.idArticulo
        WHERE A.idProyecto = @idProyecto;
        COMMIT TRANSACTION;
        PRINT 'Actualizacion completada con exito.';
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        PRINT 'Error durante la actualizacion: ' + ERROR_MESSAGE();
        THROW;
    END CATCH
END
GO

-- ============ sp_ImportarRowDataDesdeCSV
-- Sin uso desde 2026-12-23 (la importacion de RowData se hace en la aplicacion: IS_RowData + RowDataCsv, con
-- SqlBulkCopy en una transaccion). Se conserva en la BD para no romper nada; su codigo no cambia.
-- Sin transaccion explicita (como el original): cada lote queda confirmado y el
-- progreso es visible para la aplicacion, que lo lee con NOLOCK.
CREATE OR ALTER PROCEDURE dbo.sp_ImportarRowDataDesdeCSV
    @idProyecto int,
    @rutaArchivo nvarchar(400),
    @formatoArchivo nvarchar(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    -- Configurar nivel de aislamiento
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

    -- Fila de progreso del proyecto (se crea si no existe)
    IF EXISTS (SELECT 1 FROM dbo.ImportProgress WHERE idProyecto = @idProyecto)
        UPDATE dbo.ImportProgress SET Progress = 0, totalLineas = 0 WHERE idProyecto = @idProyecto;
    ELSE
        INSERT INTO dbo.ImportProgress (idProyecto, Progress, totalLineas) VALUES (@idProyecto, 0, 0);

    DELETE FROM dbo.RowData WHERE idProyecto = @idProyecto;

    -- Rutas escapadas para el SQL dinamico
    DECLARE @ruta nvarchar(MAX) = REPLACE(@rutaArchivo, N'''', N'''''');
    DECLARE @formato nvarchar(MAX) = REPLACE(@formatoArchivo, N'''', N'''''');

    -- Contar las filas del archivo CSV
    DECLARE @TotalRows INT;
    DECLARE @sql nvarchar(max);
    SET @sql = N'
        SELECT @TotalRows = COUNT(*)
        FROM OPENROWSET(
            BULK ''' + @ruta + N''',
            FORMATFILE = ''' + @formato + N'''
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
    DECLARE @BatchSize INT = 10000; -- Tamano del lote
    DECLARE @CurrentRow INT = 2;    -- Comienza desde la segunda fila
    DECLARE @BatchNumber INT = 1;   -- Numero del lote
    WHILE @CurrentRow <= @TotalRows
    BEGIN
        -- Crear comando SQL dinamico para importar por lotes
        SET @sql = N'
            BULK INSERT #TempData
            FROM ''' + @ruta + N'''
            WITH (
                FIELDTERMINATOR = '';'',
                ROWTERMINATOR = ''\n'',
                FIRSTROW = ' + CONVERT(nvarchar, @CurrentRow) + N',
                LASTROW = ' + CONVERT(nvarchar, @CurrentRow + @BatchSize - 1) + N'
            );
        ';
        EXEC sp_executesql @sql;
        -- Insertar en la tabla final con conversion de fechas
        INSERT INTO dbo.RowData (idProyecto, fecha, pedido, codProd, cantidad)
        SELECT
            @idProyecto,
            CONVERT(date, fecha, 103), -- 103 es el estilo para DD/MM/YYYY
            pedido,
            CONVERT(nvarchar(50), codProd),
            cantidad
        FROM #TempData;
        -- Eliminar los datos de la tabla temporal para el proximo lote
        TRUNCATE TABLE #TempData;
        -- Actualizar progreso
        SET @CurrentRow = @CurrentRow + @BatchSize;
        UPDATE dbo.ImportProgress SET Progress = (@CurrentRow * 100) / @TotalRows WHERE idProyecto = @idProyecto;
        SET @BatchNumber = @BatchNumber + 1;
    END;
    -- Registrar finalizacion
    UPDATE dbo.ImportProgress SET Progress = 100, totalLineas = @TotalRows - 1 WHERE idProyecto = @idProyecto;
END;
GO

-- ============ sp_IndicadoresTop20
CREATE OR ALTER PROCEDURE dbo.sp_IndicadoresTop20
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DELETE FROM dbo.IndicadoresTop20 WHERE idProyecto = @idProyecto;
        DECLARE @TotalFilas INT,
                @FilasTop20 INT,
                @porVentas DECIMAL(18,2),
                @porPedidos DECIMAL(18,2),
                @porPeso DECIMAL(18,2);
        -- Parametros de ponderacion del proyecto
        SELECT
            @porVentas = porVentas,
            @porPedidos = porPedidos,
            @porPeso = porPeso
        FROM dbo.Parametros
        WHERE idProyecto = @idProyecto;
        -- Calcular total de articulos validos del proyecto
        SELECT @TotalFilas = COUNT(*)
        FROM dbo.Articulo
        WHERE idProyecto = @idProyecto AND ventas > 0 AND ordenes > 0;
        SET @FilasTop20 = CAST(@TotalFilas * 0.20 AS INT);
        -- Insertar con ponderacion
        INSERT INTO dbo.IndicadoresTop20 (idProyecto, id, descripcion, ventas)
        SELECT TOP (@FilasTop20)
            @idProyecto,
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
            WHERE idProyecto = @idProyecto AND ventas > 0 AND ordenes > 0
        ) AS subconsulta
        ORDER BY ubicacion;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============ sp_RelacionarProductos
CREATE OR ALTER PROCEDURE dbo.sp_RelacionarProductos
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Eliminar los registros existentes del proyecto
        DELETE FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @idProyecto;
        -- Insertar nuevos registros (pares A<B que coinciden en un pedido del proyecto)
        INSERT INTO dbo.CalcIncidenciaConjunta (idProyecto, idArticuloA, idArticuloB, cantidad)
        SELECT
            @idProyecto,
            t1.idArticulo AS idArticuloA,
            t2.idArticulo AS idArticuloB,
            COUNT(*) AS cantidad
        FROM dbo.Pedido t1
        INNER JOIN dbo.Pedido t2 ON t1.codigo = t2.codigo AND t2.idProyecto = @idProyecto
        WHERE t1.idProyecto = @idProyecto
          AND t1.idArticulo < t2.idArticulo
        GROUP BY t1.idArticulo, t2.idArticulo;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============ TransfRowDataToPedidos
CREATE OR ALTER PROCEDURE dbo.TransfRowDataToPedidos
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DELETE FROM dbo.Pedido WHERE idProyecto = @idProyecto;
        -- vPedidos une Articulo y RowData del mismo proyecto
        INSERT INTO dbo.Pedido (idProyecto, codigo, fecha, idArticulo, cantidad)
        SELECT @idProyecto, codigo, fecha, idArticulo, SUM(cantidad)
        FROM dbo.vPedidos
        WHERE idProyecto = @idProyecto
        GROUP BY codigo, fecha, idArticulo;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============ sp_CopiarProyecto
-- Copia el contenido de @idOrigen en @idDestino (que ya existe en Proyecto y
-- debe estar vacio de datos: Articulo, RowData, Pedido y resultados).
-- Ids de articulo remapeados con una tabla de correspondencia (MERGE ... OUTPUT).
-- Parametros e ImportProgress: se copian los del origen (si el destino ya tiene
-- fila se sobrescribe); si el origen no tiene fila, el destino queda como esta.
CREATE OR ALTER PROCEDURE dbo.sp_CopiarProyecto
    @idOrigen int,
    @idDestino int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @idOrigen IS NULL OR @idDestino IS NULL OR @idOrigen = @idDestino
        THROW 50010, 'sp_CopiarProyecto: origen y destino deben ser proyectos distintos.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.Proyecto WHERE idProyecto = @idOrigen)
        THROW 50011, 'sp_CopiarProyecto: el proyecto origen no existe.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.Proyecto WHERE idProyecto = @idDestino)
        THROW 50012, 'sp_CopiarProyecto: el proyecto destino no existe.', 1;
    IF EXISTS (SELECT 1 FROM dbo.Articulo WHERE idProyecto = @idDestino)
       OR EXISTS (SELECT 1 FROM dbo.RowData WHERE idProyecto = @idDestino)
       OR EXISTS (SELECT 1 FROM dbo.Pedido WHERE idProyecto = @idDestino)
       OR EXISTS (SELECT 1 FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @idDestino)
       OR EXISTS (SELECT 1 FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @idDestino)
       OR EXISTS (SELECT 1 FROM dbo.IndicadoresTop20 WHERE idProyecto = @idDestino)
        THROW 50013, 'sp_CopiarProyecto: el proyecto destino ya tiene datos.', 1;

    CREATE TABLE #map (idViejo int NOT NULL PRIMARY KEY, idNuevo int NOT NULL UNIQUE);

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Articulo (correspondencia idViejo -> idNuevo)
        MERGE INTO dbo.Articulo AS dst
        USING (SELECT id, codigo, descripcion, peso, ventas, ordenes, ubicacion
               FROM dbo.Articulo WHERE idProyecto = @idOrigen) AS src
        ON 1 = 0
        WHEN NOT MATCHED THEN
            INSERT (idProyecto, codigo, descripcion, peso, ventas, ordenes, ubicacion)
            VALUES (@idDestino, src.codigo, src.descripcion, src.peso, src.ventas, src.ordenes, src.ubicacion)
        OUTPUT src.id, inserted.id INTO #map (idViejo, idNuevo);

        -- RowData
        INSERT INTO dbo.RowData (idProyecto, pedido, codProd, fecha, cantidad)
        SELECT @idDestino, pedido, codProd, fecha, cantidad
        FROM dbo.RowData
        WHERE idProyecto = @idOrigen
        ORDER BY linea;

        -- Pedido
        INSERT INTO dbo.Pedido (idProyecto, codigo, fecha, idArticulo, cantidad)
        SELECT @idDestino, p.codigo, p.fecha, m.idNuevo, p.cantidad
        FROM dbo.Pedido p
        INNER JOIN #map m ON m.idViejo = p.idArticulo
        WHERE p.idProyecto = @idOrigen
        ORDER BY p.id;

        -- CalcIncidenciaConjunta
        INSERT INTO dbo.CalcIncidenciaConjunta (idProyecto, idArticuloA, idArticuloB, cantidad)
        SELECT @idDestino, ma.idNuevo, mb.idNuevo, c.cantidad
        FROM dbo.CalcIncidenciaConjunta c
        INNER JOIN #map ma ON ma.idViejo = c.idArticuloA
        INNER JOIN #map mb ON mb.idViejo = c.idArticuloB
        WHERE c.idProyecto = @idOrigen;

        -- IndicadoresRelMixtas
        INSERT INTO dbo.IndicadoresRelMixtas (idProyecto, idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia)
        SELECT @idDestino, ma.idNuevo, r.descripcionA, mb.idNuevo, r.descripcionB, r.cantidad, r.distancia
        FROM dbo.IndicadoresRelMixtas r
        INNER JOIN #map ma ON ma.idViejo = r.idArticuloA
        INNER JOIN #map mb ON mb.idViejo = r.idArticuloB
        WHERE r.idProyecto = @idOrigen;

        -- IndicadoresTop20
        INSERT INTO dbo.IndicadoresTop20 (idProyecto, id, descripcion, ventas)
        SELECT @idDestino, m.idNuevo, t.descripcion, t.ventas
        FROM dbo.IndicadoresTop20 t
        INNER JOIN #map m ON m.idViejo = t.id
        WHERE t.idProyecto = @idOrigen;

        -- Parametros (una fila por proyecto)
        IF EXISTS (SELECT 1 FROM dbo.Parametros WHERE idProyecto = @idOrigen)
        BEGIN
            DELETE FROM dbo.Parametros WHERE idProyecto = @idDestino;
            INSERT INTO dbo.Parametros (idProyecto, porVentas, porPedidos, porPeso, porCoincidencia, nroSimulaciones,
                                        nroIndividuos, porAlmacen, valorRelFuerte, corrVentas, corrRelaciones, incluirSolInicial)
            SELECT @idDestino, porVentas, porPedidos, porPeso, porCoincidencia, nroSimulaciones,
                   nroIndividuos, porAlmacen, valorRelFuerte, corrVentas, corrRelaciones, incluirSolInicial
            FROM dbo.Parametros
            WHERE idProyecto = @idOrigen;
        END

        -- ImportProgress (describe el RowData copiado)
        IF EXISTS (SELECT 1 FROM dbo.ImportProgress WHERE idProyecto = @idOrigen)
        BEGIN
            DELETE FROM dbo.ImportProgress WHERE idProyecto = @idDestino;
            INSERT INTO dbo.ImportProgress (idProyecto, Progress, totalLineas)
            SELECT @idDestino, Progress, totalLineas
            FROM dbo.ImportProgress
            WHERE idProyecto = @idOrigen;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============ sp_EliminarProyecto
-- Borra explicitamente las tablas sin cascada y luego el proyecto; la cascada
-- desde Proyecto limpia Articulo, RowData, Parametros e ImportProgress.
CREATE OR ALTER PROCEDURE dbo.sp_EliminarProyecto
    @idProyecto int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DELETE FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @idProyecto;
        DELETE FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @idProyecto;
        DELETE FROM dbo.IndicadoresTop20 WHERE idProyecto = @idProyecto;
        DELETE FROM dbo.Pedido WHERE idProyecto = @idProyecto;
        DELETE FROM dbo.Proyecto WHERE idProyecto = @idProyecto;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
