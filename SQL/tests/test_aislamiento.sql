/* =============================================================================
   test_aislamiento.sql - aislamiento entre proyectos (esquema Proyecto)
   Ejecutar: sqlcmd -S localhost -E -C -d DPI -b -i SQL\tests\test_aislamiento.sql
   Sale con error si una asercion falla. Todo dentro de BEGIN TRAN ... ROLLBACK.
   No ejecuta los SP de importacion (BULK INSERT): puebla RowData directamente.
   XACT_ABORT OFF: la comprobacion del duplicado captura el error del indice unico
   y vuelve al SAVE TRAN; con XACT_ABORT ON la transaccion quedaria condenada
   (error 3930). Si una asercion falla, THROW + sqlcmd -b cierran la conexion y
   se revierte todo.
   ============================================================================= */
SET NOCOUNT ON;
SET XACT_ABORT OFF;
BEGIN TRAN;

DECLARE @usr nvarchar(128) = N'test-aislamiento-usuario';
DECLARE @P1 int, @P2 int, @P3 int, @n int, @n2 int, @fecha datetime = '20260115';
DECLARE @a varchar(10), @b varchar(10);

-- Instantanea por proyecto: conteos de las 8 tablas + sumas de Articulo
CREATE TABLE #snap (etiqueta varchar(10) NOT NULL, tabla varchar(30) NOT NULL, n bigint NULL);
DECLARE @sqlSnap nvarchar(max) = N'
INSERT INTO #snap (etiqueta, tabla, n)
SELECT @tag, ''Articulo'', COUNT(*) FROM dbo.Articulo WHERE idProyecto = @p
UNION ALL SELECT @tag, ''Pedido'', COUNT(*) FROM dbo.Pedido WHERE idProyecto = @p
UNION ALL SELECT @tag, ''RowData'', COUNT(*) FROM dbo.RowData WHERE idProyecto = @p
UNION ALL SELECT @tag, ''Parametros'', COUNT(*) FROM dbo.Parametros WHERE idProyecto = @p
UNION ALL SELECT @tag, ''CalcIncidenciaConjunta'', COUNT(*) FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @p
UNION ALL SELECT @tag, ''IndicadoresRelMixtas'', COUNT(*) FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @p
UNION ALL SELECT @tag, ''IndicadoresTop20'', COUNT(*) FROM dbo.IndicadoresTop20 WHERE idProyecto = @p
UNION ALL SELECT @tag, ''ImportProgress'', COUNT(*) FROM dbo.ImportProgress WHERE idProyecto = @p
UNION ALL SELECT @tag, ''SUM ventas'', ISNULL(SUM(ventas), 0) FROM dbo.Articulo WHERE idProyecto = @p
UNION ALL SELECT @tag, ''SUM ordenes'', ISNULL(SUM(ordenes), 0) FROM dbo.Articulo WHERE idProyecto = @p
UNION ALL SELECT @tag, ''SUM ubicacion'', ISNULL(SUM(ubicacion), 0) FROM dbo.Articulo WHERE idProyecto = @p
UNION ALL SELECT @tag, ''SUM Pedido.cantidad'', ISNULL(SUM(cantidad), 0) FROM dbo.Pedido WHERE idProyecto = @p';

-- 1) Proyectos P1 y P2 ---------------------------------------------------------
INSERT INTO dbo.Proyecto (nombre, cliente, elaborado, aprobado, fecha, idUsuario) VALUES ('P1', 'Cliente', 'Ela', 'Apr', GETDATE(), @usr);
SET @P1 = SCOPE_IDENTITY();
INSERT INTO dbo.Proyecto (nombre, cliente, elaborado, aprobado, fecha, idUsuario) VALUES ('P2', 'Cliente', 'Ela', 'Apr', GETDATE(), @usr);
SET @P2 = SCOPE_IDENTITY();

-- Parametros por defecto (una fila por proyecto)
INSERT INTO dbo.Parametros (idProyecto, porVentas, porPedidos, porPeso, porCoincidencia, nroSimulaciones, nroIndividuos, porAlmacen, valorRelFuerte, corrVentas, corrRelaciones, incluirSolInicial)
SELECT p, 0.40, 0.60, 0.00, 99.70, 1000000, 1000, 100.00, 63, 30, 100, 1 FROM (VALUES (@P1), (@P2)) v(p)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Parametros x WHERE x.idProyecto = v.p);

-- 2) Articulos: mismo codigo permitido entre proyectos; duplicado en P1 falla ----
-- 5 articulos por proyecto: con menos, el Top20 (20%) saldria vacio y no probaria nada
INSERT INTO dbo.Articulo (idProyecto, codigo, descripcion, peso, ventas, ordenes, ubicacion)
VALUES (@P1,'A1','Art A1',1,0,0,0),(@P1,'A2','Art A2',1,0,0,0),(@P1,'A3','Art A3',1,0,0,0),(@P1,'A4','Art A4',1,0,0,0),(@P1,'A5','Art A5',1,0,0,0),
       (@P2,'A1','Art A1',1,0,0,0),(@P2,'A2','Art A2',1,0,0,0),(@P2,'A3','Art A3',1,0,0,0),(@P2,'A4','Art A4',1,0,0,0),(@P2,'A5','Art A5',1,0,0,0);

DECLARE @duplicadoFallo bit = 0;
BEGIN TRY
    SAVE TRAN sp_dup;
    INSERT INTO dbo.Articulo (idProyecto, codigo, descripcion, peso, ventas, ordenes, ubicacion) VALUES (@P1,'A1','Duplicado',1,0,0,0);
END TRY
BEGIN CATCH
    SET @duplicadoFallo = 1;
    IF XACT_STATE() = 1 ROLLBACK TRAN sp_dup;
END CATCH;
IF @duplicadoFallo = 0 THROW 50001, 'Articulo A1 duplicado dentro de P1 deberia fallar por el indice unico (idProyecto, codigo)', 1;

-- 3) RowData con pedidos en ambos proyectos (cantidades distintas) -----------------
-- P1: 6 filas, 3 pedidos -> 3 pares; ventas 21
INSERT INTO dbo.RowData (idProyecto, pedido, codProd, fecha, cantidad)
VALUES (@P1,'O1','A1',@fecha,5),(@P1,'O1','A2',@fecha,3),
       (@P1,'O2','A1',@fecha,2),(@P1,'O2','A3',@fecha,1),
       (@P1,'O3','A4',@fecha,4),(@P1,'O3','A5',@fecha,6);
-- P2: 6 filas, 3 pedidos -> 4 pares (O1 da 3, O2 da 1); ventas 26
INSERT INTO dbo.RowData (idProyecto, pedido, codProd, fecha, cantidad)
VALUES (@P2,'O1','A1',@fecha,7),(@P2,'O1','A2',@fecha,1),(@P2,'O1','A3',@fecha,2),
       (@P2,'O2','A1',@fecha,4),(@P2,'O2','A4',@fecha,9),
       (@P2,'O3','A5',@fecha,3);

-- Filas auxiliares (no las genera ningun SP probado): IndicadoresRelMixtas en ambos, ImportProgress en P1
INSERT INTO dbo.IndicadoresRelMixtas (idProyecto, idArticuloA, descripcionA, idArticuloB, descripcionB, cantidad, distancia)
SELECT a.idProyecto, a.id, a.descripcion, b.id, b.descripcion, 1, 1
FROM dbo.Articulo a JOIN dbo.Articulo b ON b.idProyecto = a.idProyecto AND b.codigo = 'A2'
WHERE a.idProyecto IN (@P1, @P2) AND a.codigo = 'A1';
IF NOT EXISTS (SELECT 1 FROM dbo.ImportProgress WHERE idProyecto = @P1)
    INSERT INTO dbo.ImportProgress (idProyecto, Progress, totalLineas) VALUES (@P1, 100, 6);

-- 4) Procesar primero P2 y tomar su instantanea (debe tener resultados propios) ---
EXEC dbo.TransfRowDataToPedidos @idProyecto = @P2;
EXEC dbo.sp_ActualizarVentasYPedidos @idProyecto = @P2;
EXEC dbo.sp_RelacionarProductos @idProyecto = @P2;
EXEC dbo.sp_IndicadoresTop20 @idProyecto = @P2;

SELECT @n = COUNT(*) FROM dbo.Pedido WHERE idProyecto = @P2;
IF @n <> 6 THROW 50001, 'P2 deberia tener 6 filas en Pedido tras TransfRowDataToPedidos', 1;
SELECT @n = COUNT(*) FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @P2;
IF @n <> 4 THROW 50001, 'P2 deberia tener 4 filas en CalcIncidenciaConjunta tras sp_RelacionarProductos', 1;
SELECT @n = COUNT(*) FROM dbo.IndicadoresTop20 WHERE idProyecto = @P2;
IF @n <> 1 THROW 50001, 'P2 deberia tener 1 fila en IndicadoresTop20 (20% de 5 articulos)', 1;
SELECT @n = SUM(ventas) FROM dbo.Articulo WHERE idProyecto = @P2;
IF @n <> 26 THROW 50001, 'La suma de Articulo.ventas de P2 deberia ser 26', 1;
SELECT @n = COUNT(*) FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @P2;
IF @n = 0 THROW 50001, 'P2 deberia tener filas en IndicadoresRelMixtas (instantanea no vacia)', 1;

EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_antes', @p = @P2;

-- 5) Procesar P1: sus resultados son propios y P2 no cambia ----------------------------
EXEC dbo.TransfRowDataToPedidos @idProyecto = @P1;
EXEC dbo.sp_ActualizarVentasYPedidos @idProyecto = @P1;
EXEC dbo.sp_RelacionarProductos @idProyecto = @P1;
EXEC dbo.sp_IndicadoresTop20 @idProyecto = @P1;

SELECT @n = COUNT(*) FROM dbo.Pedido WHERE idProyecto = @P1;
IF @n <> 6 THROW 50001, 'P1 deberia tener 6 filas en Pedido tras TransfRowDataToPedidos', 1;
SELECT @n = COUNT(*) FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @P1;
IF @n <> 3 THROW 50001, 'P1 deberia tener 3 filas en CalcIncidenciaConjunta tras sp_RelacionarProductos', 1;
SELECT @n = COUNT(*) FROM dbo.IndicadoresTop20 WHERE idProyecto = @P1;
IF @n <> 1 THROW 50001, 'P1 deberia tener 1 fila en IndicadoresTop20 (20% de 5 articulos)', 1;
SELECT @n = SUM(ventas) FROM dbo.Articulo WHERE idProyecto = @P1;
IF @n <> 21 THROW 50001, 'La suma de Articulo.ventas de P1 deberia ser 21', 1;

EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_tras_P1', @p = @P2;
SET @a = 'P2_antes'; SET @b = 'P2_tras_P1';
SELECT @n = (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @a EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @b) x)
          + (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @b EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @a) y);
IF @n <> 0 THROW 50001, 'Procesar P1 ha cambiado datos de P2 (Pedido/Calc/Top20/RelMixtas/ventas)', 1;

-- 6) Copia P1 -> P3; P1 y P2 no cambian ----------------------------------------------
INSERT INTO dbo.Proyecto (nombre, cliente, elaborado, aprobado, fecha, idUsuario) VALUES ('P3', 'Cliente', 'Ela', 'Apr', GETDATE(), @usr);
SET @P3 = SCOPE_IDENTITY();
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P1_pre_cp', @p = @P1;
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_pre_cp', @p = @P2;

EXEC dbo.sp_CopiarProyecto @idOrigen = @P1, @idDestino = @P3;

EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P1_pos_cp', @p = @P1;
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_pos_cp', @p = @P2;
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P3_pos_cp', @p = @P3;

SET @a = 'P1_pre_cp'; SET @b = 'P1_pos_cp';
SELECT @n = (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @a EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @b) x)
          + (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @b EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @a) y);
IF @n <> 0 THROW 50001, 'Copiar P1 no debe modificar P1', 1;
SET @a = 'P2_pre_cp'; SET @b = 'P2_pos_cp';
SELECT @n = (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @a EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @b) x)
          + (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @b EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @a) y);
IF @n <> 0 THROW 50001, 'Copiar P1 a P3 no debe modificar P2', 1;

-- P3 vs P1 (mismas cifras en las tablas copiadas, incl. ventas/ordenes/ubicacion)
SELECT @n2 = COUNT(*) FROM #snap WHERE etiqueta = 'P3_pos_cp' AND tabla IN ('Articulo','Pedido','RowData','Parametros') AND n = 0;
IF @n2 <> 0 THROW 50001, 'P3 deberia tener filas copiadas en Articulo, Pedido, RowData y Parametros', 1;
SELECT @n = COUNT(*) FROM #snap s1 JOIN #snap s3 ON s3.tabla = s1.tabla AND s3.etiqueta = 'P3_pos_cp'
WHERE s1.etiqueta = 'P1_pos_cp' AND s1.tabla IN ('Articulo','Pedido','RowData','Parametros','SUM ventas','SUM ordenes','SUM ubicacion','SUM Pedido.cantidad') AND s1.n <> s3.n;
IF @n <> 0 THROW 50001, 'P3 deberia tener las mismas cifras que P1 (articulos, pedidos, rowdata, parametros, sumas de ventas/ordenes/ubicacion)', 1;

SELECT @n = (SELECT COUNT(*) FROM (SELECT codigo, descripcion, peso, ventas, ordenes, ubicacion FROM dbo.Articulo WHERE idProyecto = @P1
                                   EXCEPT SELECT codigo, descripcion, peso, ventas, ordenes, ubicacion FROM dbo.Articulo WHERE idProyecto = @P3) x)
          + (SELECT COUNT(*) FROM (SELECT codigo, descripcion, peso, ventas, ordenes, ubicacion FROM dbo.Articulo WHERE idProyecto = @P3
                                   EXCEPT SELECT codigo, descripcion, peso, ventas, ordenes, ubicacion FROM dbo.Articulo WHERE idProyecto = @P1) y);
IF @n <> 0 THROW 50001, 'Los articulos de P3 deben tener los mismos valores que los de P1 (codigo, descripcion, peso, ventas, ordenes, ubicacion)', 1;
SELECT @n = (SELECT COUNT(*) FROM (SELECT pedido, codProd, fecha, cantidad FROM dbo.RowData WHERE idProyecto = @P1
                                   EXCEPT SELECT pedido, codProd, fecha, cantidad FROM dbo.RowData WHERE idProyecto = @P3) x)
          + (SELECT COUNT(*) FROM (SELECT pedido, codProd, fecha, cantidad FROM dbo.RowData WHERE idProyecto = @P3
                                   EXCEPT SELECT pedido, codProd, fecha, cantidad FROM dbo.RowData WHERE idProyecto = @P1) y);
IF @n <> 0 THROW 50001, 'RowData de P3 debe ser identico al de P1', 1;
SELECT @n = COUNT(*) FROM dbo.Articulo a3 JOIN dbo.Articulo a1 ON a1.id = a3.id AND a1.idProyecto = @P1 WHERE a3.idProyecto = @P3;
IF @n <> 0 THROW 50001, 'Los ids de articulo de P3 deben ser distintos de los de P1', 1;
SELECT @n = COUNT(*) FROM dbo.Pedido p JOIN dbo.Articulo a ON a.id = p.idArticulo WHERE p.idProyecto = @P3 AND a.idProyecto <> @P3;
IF @n <> 0 THROW 50001, 'Los pedidos de P3 deben referenciar articulos de P3', 1;
SELECT @n = COUNT(*) FROM dbo.Pedido p WHERE p.idProyecto = @P3 AND NOT EXISTS (SELECT 1 FROM dbo.Articulo a WHERE a.id = p.idArticulo AND a.idProyecto = @P3);
IF @n <> 0 THROW 50001, 'Todos los pedidos de P3 deben tener articulo en P3', 1;

-- 7) Eliminar P1: 0 filas de P1 en las 8 tablas; P2 y P3 intactos ------------------------
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_pre_del', @p = @P2;
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P3_pre_del', @p = @P3;

EXEC dbo.sp_EliminarProyecto @idProyecto = @P1;

SELECT @n = COUNT(*) FROM dbo.Proyecto WHERE idProyecto = @P1;
IF @n <> 0 THROW 50001, 'Proyecto P1 deberia haberse eliminado', 1;
SELECT @n = (SELECT COUNT(*) FROM dbo.Articulo WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.Pedido WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.RowData WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.CalcIncidenciaConjunta WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.IndicadoresRelMixtas WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.IndicadoresTop20 WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.Parametros WHERE idProyecto = @P1)
          + (SELECT COUNT(*) FROM dbo.ImportProgress WHERE idProyecto = @P1);
IF @n <> 0 THROW 50001, 'Tras eliminar P1 no debe quedar ninguna fila de P1 en las 8 tablas', 1;

EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P2_pos_del', @p = @P2;
EXEC sp_executesql @sqlSnap, N'@tag varchar(10), @p int', @tag = 'P3_pos_del', @p = @P3;
SET @a = 'P2_pre_del'; SET @b = 'P2_pos_del';
SELECT @n = (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @a EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @b) x)
          + (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @b EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @a) y);
IF @n <> 0 OR NOT EXISTS (SELECT 1 FROM dbo.Proyecto WHERE idProyecto = @P2) THROW 50001, 'Eliminar P1 no debe tocar P2', 1;
SET @a = 'P3_pre_del'; SET @b = 'P3_pos_del';
SELECT @n = (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @a EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @b) x)
          + (SELECT COUNT(*) FROM (SELECT tabla, n FROM #snap WHERE etiqueta = @b EXCEPT SELECT tabla, n FROM #snap WHERE etiqueta = @a) y);
IF @n <> 0 OR NOT EXISTS (SELECT 1 FROM dbo.Proyecto WHERE idProyecto = @P3) THROW 50001, 'Eliminar P1 no debe tocar P3', 1;

PRINT 'test_aislamiento: OK';
ROLLBACK;
