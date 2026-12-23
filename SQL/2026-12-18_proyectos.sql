/* ============================================================================
   DPI por proyectos: migracion de esquema.
   - Crea Proyecto y anade idProyecto NOT NULL a las 8 tablas de datos.
   - Los datos anteriores se DESCARTAN (autorizado): cada tabla se vacia solo
     la primera vez, justo antes de anadirle idProyecto (idempotente despues).
   - Parametros e ImportProgress pasan a una fila por proyecto (PK idProyecto).
   - Vistas qArticulo, qRowData (sin TOP) y vPedidos exponen idProyecto.
   - Transaccional (XACT_ABORT + TRY/CATCH) e idempotente.
   - SALVAGUARDA: si alguna tabla aun sin migrar tiene filas, el script ABORTA sin
     cambios salvo que se pase la variable sqlcmd ConfirmarVaciado=SI (tras hacer
     copia de seguridad). Con las tablas vacias o ya migradas no hace falta.
   Uso (requiere sqlcmd o SSMS en modo SQLCMD; ver LEEME_despliegue_proyectos.md):
     sqlcmd -S <servidor> -E -C -d DPI -b -v ConfirmarVaciado=SI -i 2026-12-18_proyectos.sql
   Sin -v, sqlcmd avisa "No se definio la variable de script 'ConfirmarVaciado'" y
   continua como si fuera NO. (No se usa ":setvar ConfirmarVaciado NO" como valor
   por defecto porque :setvar tiene prioridad sobre -v y anularia la confirmacion.)
   ============================================================================ */
-- La confirmacion se pasa al lote principal por SESSION_CONTEXT. ":on error ignore"
-- solo cubre este lote (variable no definida); despues se vuelve a parar en error.
:on error ignore
EXEC sys.sp_set_session_context @key = N'DPI_ConfirmarVaciado', @value = N'$(ConfirmarVaciado)';
GO
:on error exit
SET XACT_ABORT ON;
SET NOCOUNT ON;

BEGIN TRY
-- ------------------------------------------- Salvaguarda del vaciado de datos
-- Tablas aun sin migrar (sin idProyecto) que tienen filas: el vaciado las perderia.
DECLARE @conDatos NVARCHAR(400) = N'';
IF COL_LENGTH('dbo.Pedido', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.Pedido) SET @conDatos += N', Pedido';
IF COL_LENGTH('dbo.CalcIncidenciaConjunta', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.CalcIncidenciaConjunta) SET @conDatos += N', CalcIncidenciaConjunta';
IF COL_LENGTH('dbo.IndicadoresRelMixtas', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.IndicadoresRelMixtas) SET @conDatos += N', IndicadoresRelMixtas';
IF COL_LENGTH('dbo.IndicadoresTop20', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.IndicadoresTop20) SET @conDatos += N', IndicadoresTop20';
IF COL_LENGTH('dbo.RowData', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.RowData) SET @conDatos += N', RowData';
IF COL_LENGTH('dbo.Articulo', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.Articulo) SET @conDatos += N', Articulo';
IF COL_LENGTH('dbo.Parametros', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.Parametros) SET @conDatos += N', Parametros';
IF COL_LENGTH('dbo.ImportProgress', 'idProyecto') IS NULL AND EXISTS (SELECT 1 FROM dbo.ImportProgress) SET @conDatos += N', ImportProgress';
IF @conDatos <> N'' AND ISNULL(CAST(SESSION_CONTEXT(N'DPI_ConfirmarVaciado') AS NVARCHAR(30)), N'') <> N'SI'
BEGIN
    DECLARE @aviso NVARCHAR(2048) = N'El script vacia las tablas de datos de DPI la primera vez. Hay datos en '
        + STUFF(@conDatos, 1, 2, N'') + N'. Haga copia de seguridad y vuelva a ejecutar con la variable ConfirmarVaciado=SI: sqlcmd -v ConfirmarVaciado=SI ...';
    THROW 50001, @aviso, 1;
END

BEGIN TRANSACTION;

-- ---------------------------------------------------------------- Proyecto
IF OBJECT_ID('dbo.Proyecto', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Proyecto] (
        [idProyecto] INT           IDENTITY(1,1) NOT NULL,
        [nombre]     VARCHAR(50)   NOT NULL,
        [cliente]    VARCHAR(50)   NOT NULL,
        [elaborado]  VARCHAR(50)   NULL,
        [aprobado]   VARCHAR(50)   NULL,
        [fecha]      DATETIME      NOT NULL CONSTRAINT [DF_Proyecto_fecha] DEFAULT (GETDATE()),
        [idUsuario]  NVARCHAR(256) NOT NULL,
        CONSTRAINT [PK_Proyecto] PRIMARY KEY CLUSTERED ([idProyecto] ASC)
    );
END

-- ------------------------------------------- Vaciado (orden por FKs) + columna
-- Hijas primero. DELETE (no TRUNCATE) porque hay tablas referenciadas.
IF COL_LENGTH('dbo.Pedido', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.Pedido;
    EXEC('ALTER TABLE dbo.Pedido ADD idProyecto INT NOT NULL');
END
IF COL_LENGTH('dbo.CalcIncidenciaConjunta', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.CalcIncidenciaConjunta;
    EXEC('ALTER TABLE dbo.CalcIncidenciaConjunta ADD idProyecto INT NOT NULL');
END
IF COL_LENGTH('dbo.IndicadoresRelMixtas', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.IndicadoresRelMixtas;
    EXEC('ALTER TABLE dbo.IndicadoresRelMixtas ADD idProyecto INT NOT NULL');
END
IF COL_LENGTH('dbo.IndicadoresTop20', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.IndicadoresTop20;
    EXEC('ALTER TABLE dbo.IndicadoresTop20 ADD idProyecto INT NOT NULL');
END
IF COL_LENGTH('dbo.RowData', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.RowData;
    EXEC('ALTER TABLE dbo.RowData ADD idProyecto INT NOT NULL');
END
IF COL_LENGTH('dbo.Articulo', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.Articulo;   -- las FK desde Pedido/Calc ya estan vacias
    EXEC('ALTER TABLE dbo.Articulo ADD idProyecto INT NOT NULL');
END

-- Parametros: quitar id y su PK; PK = idProyecto
IF COL_LENGTH('dbo.Parametros', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.Parametros;
    IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'PK_Parametros' AND parent_object_id = OBJECT_ID('dbo.Parametros'))
        ALTER TABLE dbo.Parametros DROP CONSTRAINT PK_Parametros;
    IF COL_LENGTH('dbo.Parametros', 'id') IS NOT NULL
        ALTER TABLE dbo.Parametros DROP COLUMN id;
    EXEC('ALTER TABLE dbo.Parametros ADD idProyecto INT NOT NULL');
END
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'PK_Parametros' AND parent_object_id = OBJECT_ID('dbo.Parametros'))
    EXEC('ALTER TABLE dbo.Parametros ADD CONSTRAINT PK_Parametros PRIMARY KEY CLUSTERED (idProyecto)');

-- Defaults de Parametros en BD (los valores de cada proyecto nuevo los pone ParametrosPorDefecto en C#)
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_porVentas')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_porVentas DEFAULT (0.40) FOR porVentas;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_porPedidos')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_porPedidos DEFAULT (0.60) FOR porPedidos;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_porPeso')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_porPeso DEFAULT (0.00) FOR porPeso;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_porCoincidencia')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_porCoincidencia DEFAULT (99.70) FOR porCoincidencia;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_nroSimulaciones')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_nroSimulaciones DEFAULT (1000000) FOR nroSimulaciones;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_nroIndividuos')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_nroIndividuos DEFAULT (1000) FOR nroIndividuos;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_porAlmacen')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_porAlmacen DEFAULT (100.00) FOR porAlmacen;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Parametros_incluirSolInicial')
    ALTER TABLE dbo.Parametros ADD CONSTRAINT DF_Parametros_incluirSolInicial DEFAULT (1) FOR incluirSolInicial;
-- valorRelFuerte, corrVentas y corrRelaciones ya tienen default en BD (0, 1 y 1); los de un proyecto
-- nuevo (63, 30 y 100) los pone ParametrosPorDefecto en C#.

-- ImportProgress: una fila por proyecto, PK idProyecto
IF COL_LENGTH('dbo.ImportProgress', 'idProyecto') IS NULL
BEGIN
    DELETE FROM dbo.ImportProgress;
    EXEC('ALTER TABLE dbo.ImportProgress ADD idProyecto INT NOT NULL');
END
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'PK_ImportProgress' AND parent_object_id = OBJECT_ID('dbo.ImportProgress'))
    EXEC('ALTER TABLE dbo.ImportProgress ADD CONSTRAINT PK_ImportProgress PRIMARY KEY CLUSTERED (idProyecto)');

-- --------------------------------------------------------------- FK a Proyecto
-- Con cascada: Articulo, RowData, Parametros, ImportProgress.
IF OBJECT_ID('dbo.FK_Articulo_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.Articulo ADD CONSTRAINT FK_Articulo_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto) ON DELETE CASCADE');
IF OBJECT_ID('dbo.FK_RowData_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.RowData ADD CONSTRAINT FK_RowData_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto) ON DELETE CASCADE');
IF OBJECT_ID('dbo.FK_Parametros_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.Parametros ADD CONSTRAINT FK_Parametros_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto) ON DELETE CASCADE');
IF OBJECT_ID('dbo.FK_ImportProgress_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.ImportProgress ADD CONSTRAINT FK_ImportProgress_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto) ON DELETE CASCADE');
-- Sin cascada: las borra sp_EliminarProyecto en orden y en transaccion.
IF OBJECT_ID('dbo.FK_Pedido_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.Pedido ADD CONSTRAINT FK_Pedido_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto)');
IF OBJECT_ID('dbo.FK_CalcIncidenciaConjunta_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.CalcIncidenciaConjunta ADD CONSTRAINT FK_CalcIncidenciaConjunta_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto)');
IF OBJECT_ID('dbo.FK_IndicadoresRelMixtas_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.IndicadoresRelMixtas ADD CONSTRAINT FK_IndicadoresRelMixtas_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto)');
IF OBJECT_ID('dbo.FK_IndicadoresTop20_Proyecto', 'F') IS NULL
    EXEC('ALTER TABLE dbo.IndicadoresTop20 ADD CONSTRAINT FK_IndicadoresTop20_Proyecto FOREIGN KEY (idProyecto) REFERENCES dbo.Proyecto(idProyecto)');

-- ------------------------------------------------------------------- Indices
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Articulo_idProyecto_codigo' AND object_id = OBJECT_ID('dbo.Articulo'))
    EXEC('CREATE UNIQUE INDEX UX_Articulo_idProyecto_codigo ON dbo.Articulo (idProyecto, codigo)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RowData_idProyecto' AND object_id = OBJECT_ID('dbo.RowData'))
    EXEC('CREATE INDEX IX_RowData_idProyecto ON dbo.RowData (idProyecto)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Pedido_idProyecto' AND object_id = OBJECT_ID('dbo.Pedido'))
    EXEC('CREATE INDEX IX_Pedido_idProyecto ON dbo.Pedido (idProyecto)');

-- -------------------------------------------------------------------- Vistas
-- Sin TOP; exponen idProyecto. (CREATE OR ALTER VIEW debe ir en su propio lote.)
EXEC('CREATE OR ALTER VIEW dbo.qArticulo
AS
SELECT idProyecto, id, codigo, descripcion, peso, ventas, ordenes, ubicacion
FROM   dbo.Articulo');

EXEC('CREATE OR ALTER VIEW dbo.qRowData
AS
SELECT idProyecto, linea, pedido, codProd, fecha, cantidad
FROM   dbo.RowData');

EXEC('CREATE OR ALTER VIEW dbo.vPedidos
AS
SELECT dbo.Articulo.idProyecto, dbo.RowData.pedido AS codigo, dbo.RowData.fecha, dbo.Articulo.id AS idArticulo, dbo.RowData.cantidad
FROM   dbo.Articulo INNER JOIN
       dbo.RowData ON dbo.Articulo.idProyecto = dbo.RowData.idProyecto AND dbo.Articulo.codigo = dbo.RowData.codProd');

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @msg NVARCHAR(2048) = N'Migracion fallida (revertida): ' + ERROR_MESSAGE();
    RAISERROR(@msg, 16, 1);
END CATCH
