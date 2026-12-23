#!/bin/bash
# uso: snap.sh N   -> copia fuentes (sin bin/obj/Files/packages) a D:/Copia_Seguridad/DPI_snap/N
N=$1; DST="D:\\Copia_Seguridad\\DPI_snap\\$N"
powershell -NoProfile -Command "robocopy 'D:\DESARROLLO\DPI' '$DST' /MIR /XD bin obj Files packages .vs _bak_accesos DPI.Tests\\bin DPI.Tests\\obj docs /XF *.rar *.bak* /NFL /NDL /NJH /NJS /NP | Out-Null; exit 0"
echo "snapshot $N listo"
