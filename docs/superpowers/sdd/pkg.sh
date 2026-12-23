#!/bin/bash
# uso: pkg.sh N_BASE N_TAG -> diff entre snapshot N_BASE y el estado actual, a packages/task-N_TAG.diff
BASE="/d/Copia_Seguridad/DPI_snap/$1"; OUT="/d/DESARROLLO/DPI/docs/superpowers/sdd/packages/task-$2.diff"
cd /d/DESARROLLO/DPI && diff -ruN -U8 --exclude=bin --exclude=obj --exclude=Files --exclude=packages --exclude=.vs --exclude=_bak_accesos --exclude=docs --exclude='*.rar' --exclude='*.bak*' --exclude='*.suo' "$BASE" . > "$OUT"; echo "$OUT ($(wc -l < "$OUT") lineas)"
