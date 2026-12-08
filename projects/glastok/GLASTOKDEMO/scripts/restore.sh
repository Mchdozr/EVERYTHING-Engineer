#!/usr/bin/env bash
# GlaStok yedekten geri yükleme ve geri yükleme tatbikatı.
#
# Tatbikat (canlı veriye dokunmaz): yedeği EstokDemo_DR adıyla yükler, tablo sayılarını canlı
# veritabanıyla karşılaştırır ve kopyayı siler (--keep ile bırakılır):
#   bash scripts/restore.sh backups/estokdemo_YYYYMMDD_HHMMSS.bak
#
# Canlı veritabanının üzerine yazma (API durdurulur, sonra yeniden başlatılır):
#   CONFIRM_RESTORE=EstokDemo bash scripts/restore.sh backups/estokdemo_....bak --target EstokDemo
#
# Ortam: BACKUP_CONTAINER (<önek>-sqlserver), API_CONTAINER (<önek>-api), BACKUP_DB (EstokDemo),
#        BACKUP_HOST_DIR (backups — compose'da /var/opt/mssql/backup'a bağlı klasör),
#        CONTAINER_PREFIX (estok), ENV_FILE (müşteri kurulumunda customers/<müşteri>/.env; ÜRN-06).
set -euo pipefail
cd "$(dirname "$0")/.."

LIVE_DB="${BACKUP_DB:-EstokDemo}"
SQL_DIR="/var/opt/mssql/backup"
DATA_DIR="/var/opt/mssql/data"

read_env() {
  local file line value
  # ÜRN-06: müşteri kurulumunda (ENV_FILE) yalnızca müşterinin .env'si okunur; demo .env'sine düşülmez.
  for file in ${ENV_FILE:-.env.production .env}; do
    [[ -f "$file" ]] || continue
    line=$(grep -E "^$1=" "$file" | tail -n 1 || true)
    [[ -n "$line" ]] || continue
    value="${line#*=}"
    value="${value%$'\r'}"
    if [[ "$value" =~ ^\"(.*)\"$ || "$value" =~ ^\'(.*)\'$ ]]; then value="${BASH_REMATCH[1]}"; fi
    printf '%s' "$value"
    return 0
  done
  return 1
}

PREFIX="${CONTAINER_PREFIX:-$(read_env CONTAINER_PREFIX || echo estok)}"
CONTAINER="${BACKUP_CONTAINER:-${PREFIX}-sqlserver}"
API_CONTAINER="${API_CONTAINER:-${PREFIX}-api}"
HOST_DIR="${BACKUP_HOST_DIR:-$(read_env BACKUP_HOST_DIR || echo backups)}"

usage() { sed -n '2,13p' "$0"; exit 1; }

BACKUP="${1:-}"
[[ -n "$BACKUP" ]] || usage
shift
TARGET="${LIVE_DB}_DR"
KEEP_COPY=false
while (( $# > 0 )); do
  case "$1" in
    --target) TARGET="${2:?--target değer ister}"; shift 2 ;;
    --keep) KEEP_COPY=true; shift ;;
    *) usage ;;
  esac
done

[[ -f "$BACKUP" ]] || { echo "HATA: $BACKUP yok" >&2; exit 1; }
# SQL Server dosyayı yalnızca bağlı klasörden görür.
[[ "$(cd "$(dirname "$BACKUP")" && pwd -P)" == "$(cd "$HOST_DIR" && pwd -P)" ]] \
  || { echo "HATA: yedek dosyası $HOST_DIR klasöründe olmalı (konteynerde $SQL_DIR)" >&2; exit 1; }
[[ "$TARGET" =~ ^[A-Za-z0-9_]+$ ]] || { echo "HATA: geçersiz veritabanı adı: $TARGET" >&2; exit 1; }
FILE="$(basename "$BACKUP")"

if [[ "$TARGET" == "$LIVE_DB" && "${CONFIRM_RESTORE:-}" != "$LIVE_DB" ]]; then
  echo "HATA: canlı veritabanının ($LIVE_DB) üzerine yazılacak. Önce güncel bir yedek alın."
  echo "Devam etmek için: CONFIRM_RESTORE=$LIVE_DB bash scripts/restore.sh $BACKUP --target $LIVE_DB"
  exit 1
fi


SA_PASSWORD="${SA_PASSWORD:-$(read_env SA_PASSWORD || true)}"
[[ -n "$SA_PASSWORD" ]] || { echo "HATA: SA_PASSWORD bulunamadı (.env)" >&2; exit 1; }
export SQLCMDPASSWORD="$SA_PASSWORD"

SQLCMD=""
for candidate in /opt/mssql-tools18/bin/sqlcmd /opt/mssql-tools/bin/sqlcmd; do
  if docker exec "$CONTAINER" test -x "$candidate" 2>/dev/null; then SQLCMD="$candidate"; break; fi
done
[[ -n "$SQLCMD" ]] || { echo "HATA: $CONTAINER içinde sqlcmd yok" >&2; exit 1; }

sql() { docker exec -e SQLCMDPASSWORD "$CONTAINER" "$SQLCMD" -S localhost -U sa -C -b "$@"; }
scalar() { sql -h -1 -W -Q "SET NOCOUNT ON; $1" | tr -d '\r' | head -n 1; }

echo "=== Doğrulama: $FILE ==="
sql -Q "RESTORE VERIFYONLY FROM DISK = N'$SQL_DIR/$FILE' WITH CHECKSUM"

# Mantıksal dosya adları (veri: D, log: L)
mapfile -t files < <(sql -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$SQL_DIR/$FILE'" | tr -d '\r')
moves=""
for row in "${files[@]}"; do
  IFS='|' read -r logical _physical type _rest <<<"$row"
  [[ -n "$logical" ]] || continue
  case "$type" in
    D) moves+=", MOVE N'$logical' TO N'$DATA_DIR/${TARGET}.mdf'" ;;
    L) moves+=", MOVE N'$logical' TO N'$DATA_DIR/${TARGET}_log.ldf'" ;;
  esac
done
[[ -n "$moves" ]] || { echo "HATA: yedekte dosya listesi okunamadı" >&2; exit 1; }

api_stopped=false
reopen() {
  # Hata olsa da veritabanı tek kullanıcı modunda, API kapalı kalmasın.
  sql -Q "IF DB_ID(N'$TARGET') IS NOT NULL ALTER DATABASE [$TARGET] SET MULTI_USER" >/dev/null || true
  if [[ "$api_stopped" == true ]]; then
    echo "API başlatılıyor ($API_CONTAINER)..."
    docker start "$API_CONTAINER" >/dev/null || true
  fi
}
trap reopen EXIT

if [[ "$TARGET" == "$LIVE_DB" ]]; then
  if docker ps --format '{{.Names}}' | grep -qx "$API_CONTAINER"; then
    echo "API durduruluyor ($API_CONTAINER)..."
    docker stop "$API_CONTAINER" >/dev/null
    api_stopped=true
  fi
  sql -Q "IF DB_ID(N'$TARGET') IS NOT NULL ALTER DATABASE [$TARGET] SET SINGLE_USER WITH ROLLBACK IMMEDIATE"
fi

echo "=== Geri yükleme: $FILE → $TARGET ==="
sql -Q "RESTORE DATABASE [$TARGET] FROM DISK = N'$SQL_DIR/$FILE' WITH REPLACE, CHECKSUM, STATS = 25$moves"

if [[ "$TARGET" != "$LIVE_DB" ]]; then
  echo "=== Tatbikat karşılaştırması ($LIVE_DB ↔ $TARGET) ==="
  status=0
  for table in Products StockMovements SalesOrders Invoices Customers Users; do
    live=$(scalar "SELECT COUNT_BIG(*) FROM [$LIVE_DB].dbo.[$table]")
    copy=$(scalar "SELECT COUNT_BIG(*) FROM [$TARGET].dbo.[$table]")
    mark="="; [[ "$live" == "$copy" ]] || { mark="≠ (yedekten sonra değişmiş olabilir)"; status=2; }
    printf '%-16s canlı %-10s yedek %-10s %s\n' "$table" "$live" "$copy" "$mark"
  done
  if [[ "$KEEP_COPY" == false ]]; then
    trap - EXIT
    sql -Q "ALTER DATABASE [$TARGET] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$TARGET]"
    echo "Tatbikat kopyası silindi ($TARGET)."
  fi
  exit "$status"
fi

echo "Geri yükleme tamamlandı: $TARGET"
