#!/bin/bash
# uso: brief.sh N -> briefs/task-N-brief.md (restricciones globales + texto de la tarea N)
P=/d/DESARROLLO/DPI/docs/superpowers/plans/2026-12-18-dpi-proyectos.md; W=/d/DESARROLLO/DPI/docs/superpowers/sdd; N=$1
{ echo "# Brief Tarea $N (plan: $P ; spec: D:\\DESARROLLO\\DPI\\docs\\superpowers\\specs\\2026-12-18-dpi-proyectos-design.md)"; echo;
  awk '/^## Restricciones globales/{f=1} /^## Foco de revision/{f=0} f' "$P"; echo;
  awk -v n="### Tarea $N:" 'index($0,n)==1{f=1;print;next} /^### Tarea /{f=0} /^## Autorrevision/{f=0} f' "$P"; } > "$W/briefs/task-$N-brief.md"; echo "$W/briefs/task-$N-brief.md"
