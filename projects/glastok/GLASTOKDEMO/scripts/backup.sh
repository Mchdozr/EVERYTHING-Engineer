#!/usr/bin/env bash
# GlaStok veritabanı yedeği — BACKUP ... WITH CHECKSUM + RESTORE VERIFYONLY.
# Kullanım (sunucuda): bash scripts/backup.sh          (cron: DEPLOY.md §11)
#
# Ortam değişkenleri (hepsi isteğe bağlı):
#   BACKUP_KEEP=14                 yerelde tutulacak doğrulanmış yedek sayısı
#   BACKUP_DB=EstokDemo            yedeklenecek veritabanı
#   BACKUP_CONTAINER=estok-sqlserver   (varsayılan: <CONTAINER_PREFIX>-sqlserver)
#   BACKUP_HOST_DIR=backups        compose'da /var/opt/mssql/backup'a bağlanan klasör
#   ENV_FILE=customers/<müşteri>/.env  müşteri kurulumu (ÜRN-06; customers/<müşteri>/glastok.sh verir)
#   BACKUP_RCLONE_REMOTE=remote:yol    verilirse doğrulanan yedek rclone ile sunucu dışına kopyalanır
#   BACKUP_ALERT_TELEGRAM_CHAT_ID=...  verilirse hata durumunda TELEGRAM_BOT_TOKEN ile uyarı gönderilir
#
# Hata durumunda çıkış kodu 1'dir ve eski yedekler SİLİNMEZ (OPS-01). Express'te COMPRESSION
# desteklenmediği için kullanılmaz (OPS-02). Yedek klasörü SQL Server kullanıcısına (uid 10001)
# ait olmalıdır (OPS-03); script root ile çalışırsa sahipliği kendisi düzeltir.
set -euo pipefail
cd "$(dirname "$0")/.."

DB="${BACKUP_DB:-EstokDemo}"
KEEP="${BACKUP_KEEP:-14}"
SQL_DIR="/var/opt/mssql/backup"
MSSQL_UID=10001

# .env değerini kabuk yorumlamadan oku (şifrelerde $, ! vb. olabilir).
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

alert() {
  local chat="${BACKUP_ALERT_TELEGRAM_CHAT_ID:-}" token="${TELEGRAM_BOT_TOKEN:-$(read_env TELEGRAM_BOT_TOKEN || true)}"
  [[ -n "$chat" && -n "$token" ]] || return 0
  curl -fsS -m 15 "https://api.telegram.org/bot${token}/sendMessage" \
    --data-urlencode "chat_id=${chat}" \
    --data-urlencode "text=GlaStok yedek HATASI ($(hostname)): $1" >/dev/null || true
}

fail() {
  echo "HATA: $1" >&2
  alert "$1"
  exit 1
}

PREFIX="${CONTAINER_PREFIX:-$(read_env CONTAINER_PREFIX || echo estok)}"
CONTAINER="${BACKUP_CONTAINER:-${PREFIX}-sqlserver}"
HOST_DIR="${BACKUP_HOST_DIR:-$(read_env BACKUP_HOST_DIR || echo backups)}"

SA_PASSWORD="${SA_PASSWORD:-$(read_env SA_PASSWORD || true)}"
[[ -n "$SA_PASSWORD" ]] || fail "SA_PASSWORD bulunamadı (.env)"
export SQLCMDPASSWORD="$SA_PASSWORD"   # şifre komut satırında (ps) görünmesin

SQLCMD=""
for candidate in /opt/mssql-tools18/bin/sqlcmd /opt/mssql-tools/bin/sqlcmd; do
  if docker exec "$CONTAINER" test -x "$candidate" 2>/dev/null; then SQLCMD="$candidate"; break; fi
done
[[ -n "$SQLCMD" ]] || fail "$CONTAINER içinde sqlcmd yok (Azure SQL Edge imajında bulunmaz; SQL Server 2022'ye geçin — OPS-07)"

sql() {
  # -b: T-SQL hatasında sıfır olmayan çıkış kodu (OPS-01)
  docker exec -e SQLCMDPASSWORD "$CONTAINER" "$SQLCMD" -S localhost -U sa -C -b -Q "$1"
}

mkdir -p "$HOST_DIR"
if [[ "$(id -u)" -eq 0 ]]; then
  chown "$MSSQL_UID:0" "$HOST_DIR"
  chmod 0770 "$HOST_DIR"
fi

TIMESTAMP=$(date +%Y%m%d_%H%M%S)
FILE="estokdemo_${TIMESTAMP}.bak"

echo "=== GlaStok DB yedeği: $DB → $HOST_DIR/$FILE ==="
sql "BACKUP DATABASE [$DB] TO DISK = N'$SQL_DIR/$FILE' WITH FORMAT, INIT, CHECKSUM, STATS = 25" \
  || fail "BACKUP DATABASE başarısız ($DB)"
sql "RESTORE VERIFYONLY FROM DISK = N'$SQL_DIR/$FILE' WITH CHECKSUM" \
  || fail "RESTORE VERIFYONLY başarısız ($FILE)"
[[ -s "$HOST_DIR/$FILE" ]] || fail "$HOST_DIR/$FILE oluşmadı (klasör $SQL_DIR'a bağlı mı?)"
echo "Yedek doğrulandı: $HOST_DIR/$FILE ($(du -h "$HOST_DIR/$FILE" | cut -f1))"

if [[ -n "${BACKUP_RCLONE_REMOTE:-}" ]]; then
  rclone copy "$HOST_DIR/$FILE" "$BACKUP_RCLONE_REMOTE" || fail "rclone ile sunucu dışı kopya başarısız ($BACKUP_RCLONE_REMOTE)"
  echo "Sunucu dışı kopya: $BACKUP_RCLONE_REMOTE/$FILE"
fi

# Eski yedekler yalnızca yeni yedek doğrulandıktan sonra silinir.
mapfile -t old < <(ls -1t "$HOST_DIR"/estokdemo_*.bak 2>/dev/null | tail -n +"$((KEEP + 1))")
if (( ${#old[@]} > 0 )); then
  rm -f -- "${old[@]}"
  echo "Eski yedekler silindi: ${#old[@]} (son $KEEP tutuluyor)"
fi
