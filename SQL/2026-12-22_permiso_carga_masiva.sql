-- *** OBSOLETO desde 2026-12-23: NO EJECUTAR. ***
-- La importacion de RowData ya no usa BULK INSERT/OPENROWSET (la hace la aplicacion con SqlBulkCopy), asi que el
-- permiso ADMINISTER BULK OPERATIONS ya no es necesario. Si se concedio, se recomienda retirarlo:
--     USE master; REVOKE ADMINISTER BULK OPERATIONS FROM [dpi];
-- Se conserva solo como historico.
--
-- Permiso de carga masiva para el login SQL `dpi` (el de la cadena de conexion "DPI" de Web.config).
--
-- Para que sirve: sp_ImportarRowDataDesdeCSV usa OPENROWSET(BULK ...) y BULK INSERT para leer el CSV de RowData.
-- Sin este permiso la importacion falla con "No tiene permiso para utilizar la instruccion de carga masiva".
--
-- Ejecutar UNA VEZ por servidor, con un login sysadmin (p. ej. Windows auth del administrador):
--     sqlcmd -S <servidor> -E -b -i 2026-12-22_permiso_carga_masiva.sql
-- Es un permiso A NIVEL DE SERVIDOR (no de base de datos), por eso va en master. Es idempotente: se puede repetir.
-- Decision del administrador: concede al login la capacidad de leer ficheros del disco del servidor SQL via BULK.

USE master;
GO

IF SUSER_ID('dpi') IS NULL
    RAISERROR('El login dpi no existe en este servidor. Revise el usuario de la cadena de conexion DPI en Web.config.', 16, 1);
ELSE
BEGIN
    GRANT ADMINISTER BULK OPERATIONS TO [dpi];
    PRINT 'Concedido ADMINISTER BULK OPERATIONS a dpi.';
END
GO

-- Comprobacion: debe aparecer CONNECT SQL y ADMINISTER BULK OPERATIONS.
SELECT permission_name, state_desc
FROM sys.server_permissions
WHERE grantee_principal_id = SUSER_ID('dpi');
GO

/* ------------------------------------------------------------------------------------------------------------
   Requisito aparte (no es SQL): la cuenta del servicio de SQL Server debe poder LEER la carpeta donde la web deja
   el CSV (Content\Files). En este equipo el servicio corre como  NT Service\MSSQLSERVER.  Desde un cmd de administrador:

       icacls "D:\DESARROLLO\DPI\DPI\Content\Files" /grant "NT Service\MSSQLSERVER":(OI)(CI)R

   En el servidor de produccion, use la ruta publicada de la web (la carpeta Content\Files de la aplicacion).
   Si SQL Server estuviera en otra maquina, la carpeta debe ser un recurso compartido accesible por esa cuenta.
------------------------------------------------------------------------------------------------------------ */
