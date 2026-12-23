# Despliegue de DPI por proyectos

Guía para pasar una instalación de DPI anterior (un único conjunto de datos) a la versión por proyectos.

> **Importante: los datos actuales de DPI se pierden la primera vez.** El script de migración vacía las tablas de
> datos (Articulo, RowData, Pedido, CalcIncidenciaConjunta, IndicadoresRelMixtas, IndicadoresTop20, Parametros e
> ImportProgress) antes de añadirles la columna `idProyecto`. Después de la migración hay que crear los proyectos y
> volver a importar los datos desde la aplicación.

## 1. Requisitos

- SQL Server **2016 SP1 o superior** (los scripts usan `CREATE OR ALTER` y `SESSION_CONTEXT`).
- `sqlcmd` (o SQL Server Management Studio con el **modo SQLCMD** activado: menú *Consulta > Modo SQLCMD*; sin ese modo
  el script no se ejecuta).
- Permisos de `db_owner` (o equivalentes para modificar el esquema) en la base de datos `DPI`. No hace falta ningún
  permiso de servidor: desde 2026-12-23 la web ya no usa carga masiva de SQL Server (ver el punto 6).

## 2. Copia de seguridad previa

Haga una copia completa de la base de datos antes de empezar, por ejemplo:

```sql
BACKUP DATABASE [DPI] TO DISK = N'<ruta>\DPI_previo_proyectos.bak' WITH INIT, CHECKSUM;
```

Guarde también una copia de la web publicada (carpeta del sitio en IIS).

## 3. Parar la web

Detenga el sitio o el grupo de aplicaciones de DPI en IIS (o publique un `app_offline.htm`) para que nadie use la
aplicación durante la migración.

## 4. Migrar el esquema

Desde la carpeta `SQL`:

```
sqlcmd -S <servidor> -d DPI -E -b -v ConfirmarVaciado=SI -i 2026-12-18_proyectos.sql
```

- `-E` usa la autenticación de Windows (o use `-U <usuario> -P <contraseña>`). Añada `-C` si el certificado del servidor
  no es de confianza.
- `-b` hace que `sqlcmd` termine con error si algo falla (el script es transaccional: si falla, no cambia nada).
- **Salvaguarda:** si el esquema aún no está migrado y alguna de las tablas tiene filas, el script **se detiene sin
  cambiar nada** a menos que se pase `-v ConfirmarVaciado=SI`. El mensaje indica qué tablas tienen datos. Pase esa
  variable solo después de hacer la copia de seguridad.
- Si se ejecuta sin `-v`, `sqlcmd` muestra el aviso «No se definió la variable de script 'ConfirmarVaciado'» y sigue
  como si fuera `NO`: con las tablas vacías o ya migradas, el script se completa igualmente.
- El script es idempotente: se puede volver a ejecutar sin problemas (ya no vacía nada).
- En SSMS (modo SQLCMD), para confirmar el vaciado escriba `:setvar ConfirmarVaciado SI` como primera línea de la
  ventana antes del contenido del script.

## 5. Procedimientos almacenados

```
sqlcmd -S <servidor> -d DPI -E -b -i 2026-12-18_proyectos_sp.sql
```

También es idempotente.

## 5b. Ajustes de las importaciones (2026-12-23)

Con la web **parada** (el `ALTER TABLE` toma un bloqueo de esquema Sch-M sobre RowData):

```
sqlcmd -S <servidor> -d DPI -E -b -i 2026-12-23_ajustes_importacion.sql
```

- Ensancha `RowData.pedido` y `RowData.codProd` a `varchar(50)` (como `Articulo.codigo`) y deja **de confianza** las
  claves externas (`WITH CHECK CHECK CONSTRAINT`).
- Es idempotente: si ya está aplicado, informa «sin cambios».

## 5c. Descripciones de los indicadores (2026-12-24)

```
sqlcmd -S <servidor> -d DPI -E -b -i 2026-12-24_descripciones_indicadores.sql
```

- Ensancha `IndicadoresTop20.descripcion` e `IndicadoresRelMixtas.descripcionA`/`descripcionB` de `varchar(50)` a
  `varchar(100)` (como `Articulo.descripcion`). Sin él, con artículos de descripción de 51 a 100 caracteres, el paso 4
  de *Actualizar* («Actualizar Indicadores») falla. Debe ir junto con la nueva versión de la web (su modelo EF ya
  espera 100).
- No toca datos y conserva `NOT NULL` y la collation. Es idempotente: si ya está aplicado, informa «sin cambios».
- Toma un bloqueo de esquema breve sobre esas dos tablas: mejor con la web parada.

## 5d. Marcador de actualización completada (2026-12-25)

```
sqlcmd -S <servidor> -d DPI -E -b -i 2026-12-25_actualizacion_completa.sql
```

- Añade `Proyecto.actualizacionCompleta` (`bit NOT NULL DEFAULT 0`). La web lo pone a 0 al empezar cualquiera de los
  cuatro pasos de *Actualizar* y al reimportar con éxito el maestro o el RowData, y a 1 solo cuando el paso 4 termina
  bien. El menú habilita *Datos Calculados* y *Algoritmo de Ubicación* solo con el marcador a 1 (antes bastaba con que
  el paso 3 hubiera dejado relaciones calculadas aunque fallara el paso 4).
- Al crear la columna, los proyectos que ya tienen relaciones calculadas quedan con 1 (conservan su nivel de menú).
  Es idempotente: si la columna ya existe, informa «sin cambios» y no toca datos.
- Debe ir junto con la nueva versión de la web (su modelo EF ya espera la columna).

## 6. Carga masiva: el permiso ya NO es necesario

Desde 2026-12-23 la importación de RowData la hace la propia aplicación (lee el CSV, lo valida y lo inserta con
`SqlBulkCopy` en una transacción); `sp_ImportarRowDataDesdeCSV` queda en la base de datos sin uso. Por tanto:

- El inicio de sesión de la web (`dpi`) **no necesita** el permiso de servidor `ADMINISTER BULK OPERATIONS`. Si se
  concedió con el script `2026-12-22_permiso_carga_masiva.sql` (ahora marcado como obsoleto), se recomienda retirarlo:

```sql
USE master;
REVOKE ADMINISTER BULK OPERATIONS FROM [dpi];
```

- SQL Server ya no lee ningún fichero de la web. Los ficheros subidos se guardan temporalmente en la carpeta
  `App_Data\Importaciones` del sitio (la crea la aplicación; IIS no la sirve) y se borran al terminar cada
  importación: la identidad del grupo de aplicaciones debe poder escribir en `App_Data`.

## 7. Publicar la web

Publique la nueva versión de DPI sobre el sitio, revise las cadenas de conexión de `Web.config` (`DPI`,
`DPIEntities`, `DefaultConnection`, `UsuariosEntities`) y vuelva a arrancar el sitio o el grupo de aplicaciones.

## 8. Acceso de los usuarios (base de datos Usuarios)

El inicio de sesión comprueba en la base de datos `Usuarios` que exista el sistema con `Sistemas.Descripcion = 'DPI'`
y que el usuario tenga algún rol de ese sistema (`Roles.idSistema`) asignado en `Accesos`. Si no existen, dé de alta
según corresponda:

1. El sistema `DPI` en `Sistemas`.
2. Los roles del sistema en `Roles` (con el `idSistema` de DPI).
3. Los accesos de cada usuario en `Accesos` (usuario + rol).

Los proyectos se comparten entre los usuarios de la misma empresa (`AspNetUsers.idEmpresa`), por lo que cada usuario
debe tener la empresa correcta.

## 9. Marcha atrás (rollback)

Restaure la copia de seguridad del punto 2 y vuelva a publicar la versión anterior de la web:

```sql
USE master;
ALTER DATABASE [DPI] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [DPI] FROM DISK = N'<ruta>\DPI_previo_proyectos.bak' WITH REPLACE;
ALTER DATABASE [DPI] SET MULTI_USER;
```

## 10. Importaciones grandes y bloqueos

Desde la corrección de las importaciones (2026-12-23) la importación del CSV de RowData es **todo o nada**: la
aplicación valida primero el fichero entero sin tocar la base de datos y, si no hay errores, hace **una sola
transacción** que borra el RowData del proyecto y sus datos calculados (CalcIncidenciaConjunta, Pedido,
IndicadoresRelMixtas e IndicadoresTop20), reinicia las ventas, órdenes y ubicaciones de sus artículos e inserta todas
las filas. La importación del maestro de artículos (Excel) tiene una transacción parecida: valida el libro entero y
después, en una sola transacción, borra los calculados y los artículos del proyecto e inserta los nuevos (con tablas
pequeñas el efecto de los bloqueos es mucho menor).

- Mientras dura esa transacción, SQL Server puede escalar los bloqueos de fila a un bloqueo de **toda la tabla
  RowData** (lo hace al superar unas 5.000 filas bloqueadas en una instrucción; aquí se insertan lotes de 5.000 filas
  y el borrado de un proyecto grande toca muchas más). Con el nivel de aislamiento por defecto (READ COMMITTED con
  bloqueos), las lecturas de RowData de **otros proyectos** esperan hasta que termine la importación.
- Duración medida: unos **45 segundos por millón de filas** (validación unos 5 s + inserción unos 40 s, en el equipo
  de desarrollo).
- Riesgo: si otro usuario consulta RowData (pantalla de datos, "Actualizar tabla de pedidos"...) durante una
  importación grande, su petición puede esperar o fallar por tiempo de espera (timeout de la consulta, 30 s por
  defecto en ADO.NET) y tendrá que repetirla.
- Recomendación (no se ha ejecutado): activar las lecturas con versión de fila para que las lecturas no esperen a
  las escrituras. Hacerlo en una **ventana de mantenimiento** (desconecta las sesiones abiertas):

```sql
ALTER DATABASE DPI SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
```

  Coste: SQL Server guarda las versiones anteriores de las filas modificadas en **tempdb** (más uso de tempdb y algo
  más de E/S durante las importaciones). Las escrituras entre sí siguen bloqueándose como hasta ahora.
