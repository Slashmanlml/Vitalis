#!/bin/sh
# Copias de seguridad de Vitalis. Corre dentro del contenedor vitalis-mesa-respaldo.
#   ciclo               copia al arrancar y después una por día
#   ahora               una copia en el momento
#   probar              hace una copia, la restaura en una base aparte y compara tabla por tabla
#   restaurar ARCHIVO   vuelve la base de Vitalis a esa copia (todo o nada)
set -u
DIR=/respaldos
DIAS="${DIAS:-14}"
PRUEBA=vitalis_prueba_restauracion

ahora() {
  fecha=$(date +%Y-%m-%d_%H%M%S)
  archivo="vitalis_$fecha.dump"
  # Se escribe con otro nombre y se renombra al final: una copia a medias nunca
  # queda con nombre de copia buena.
  if pg_dump --format=custom --file="$DIR/$archivo.parcial" &&
     pg_restore --list "$DIR/$archivo.parcial" > /dev/null &&
     tar -czf "$DIR/adjuntos_$fecha.tar.gz" -C /adjuntos .; then
    mv "$DIR/$archivo.parcial" "$DIR/$archivo"
    (cd "$DIR" && sha256sum "$archivo" "adjuntos_$fecha.tar.gz" > "vitalis_$fecha.sha256")
    find "$DIR" -maxdepth 1 \( -name 'vitalis_*.dump' -o -name 'vitalis_*.sha256' -o -name 'adjuntos_*.tar.gz' \) -mtime +"$DIAS" -delete
    ULTIMA="$archivo"
    echo "OK  Copia hecha: $archivo ($(du -h "$DIR/$archivo" | cut -f1)), con los archivos adjuntos."
  else
    rm -f "$DIR/$archivo.parcial" "$DIR/adjuntos_$fecha.tar.gz"
    echo "ERROR  No se pudo hacer la copia."
    return 1
  fi
}

huella_ok() {
  suma="$DIR/${1%.dump}.sha256"
  [ -f "$suma" ] || { echo "AVISO  Esta copia no tiene huella SHA-256 para comparar."; return 0; }
  grep "  $1\$" "$suma" | (cd "$DIR" && sha256sum -c - > /dev/null 2>&1) \
    && echo "OK  La huella SHA-256 coincide: el archivo no se alteró." \
    || { echo "ERROR  La huella SHA-256 no coincide: la copia está dañada."; return 1; }
}

filas() {
  psql -d "$1" -Atc "select tablename from pg_tables where schemaname='public' order by 1" | while read -r t; do
    echo "$t $(psql -d "$1" -Atc "select count(*) from public.\"$t\"" < /dev/null)"
  done
}

probar() {
  ahora || return 1
  huella_ok "$ULTIMA" || return 1
  dropdb --if-exists --force "$PRUEBA" && createdb "$PRUEBA" || return 1
  if ! pg_restore --exit-on-error --no-owner -d "$PRUEBA" "$DIR/$ULTIMA"; then
    echo "ERROR  La copia no se pudo restaurar."; dropdb --force "$PRUEBA"; return 1
  fi
  filas "$PGDATABASE" > /tmp/real; filas "$PRUEBA" > /tmp/copia
  dropdb --force "$PRUEBA"
  [ -s /tmp/real ] || { echo "ERROR  No se pudieron leer las tablas."; return 1; }
  if cmp -s /tmp/real /tmp/copia; then
    echo "OK  Restauración probada: $(wc -l < /tmp/copia) tablas y $(awk '{s+=$2} END {print s}' /tmp/copia) registros, iguales a los del sistema."
  else
    echo "ERROR  Hay diferencias (o alguien usó el sistema durante la prueba: repetirla):"
    diff /tmp/real /tmp/copia; return 1
  fi
}

restaurar() {
  case "${1:-}" in vitalis_*.dump) ;; *) echo "ERROR  Nombre de copia inválido."; return 1;; esac
  case "$1" in */*) echo "ERROR  Nombre de copia inválido."; return 1;; esac
  [ -f "$DIR/$1" ] || { echo "ERROR  No existe $1."; return 1; }
  huella_ok "$1" || return 1
  echo "Antes de restaurar, se guarda el estado actual."
  ahora || return 1
  # Una sola transacción: si algo falla, la base queda como estaba.
  if pg_restore --clean --if-exists --no-owner --single-transaction --exit-on-error -d "$PGDATABASE" "$DIR/$1"; then
    echo "OK  Base restaurada desde $1."
  else
    echo "ERROR  Falló la restauración; la base quedó como estaba."; return 1
  fi
}

case "${1:-}" in
  ciclo) trap 'exit 0' TERM INT
         while true; do ahora; sleep 86400 & wait $!; done;;
  ahora) ahora;;
  probar) probar;;
  restaurar) restaurar "${2:-}";;
  *) echo "Uso: respaldo.sh ciclo|ahora|probar|restaurar ARCHIVO"; exit 2;;
esac
