#!/usr/bin/env bash
# ÜRN-06: yeni müşteri kurulumu için ayrı ve çakışmasız bir kurulum hazırlar (sunucuda, GLASTOKDEMO'da).
#   bash scripts/provision-customer.sh <müşteri> --ui-domain stok.firma.com --api-domain api.stok.firma.com \
#        --ui-port 8181 --api-port 8180 [--telegram-chat-id <id>]
# Üretilenler (git'e girmez):
#   customers/<müşteri>/.env       sırlar (chmod 600): rastgele SA, JWT, admin, uygulama DB şifreleri
#   customers/<müşteri>/api.env    API konteynerine giden uygulama ayarları (Telegram token vb.; SA yok)
#   customers/<müşteri>/glastok.sh install | compose ... | migrate | backup | restore | health | init-db-user
#   customers/<müşteri>/backups/   bu müşterinin yedekleri
# Her müşteri ayrı compose projesidir (glastok-<müşteri>): volume, ağ ve konteyner adları müşteriye özel;
# bir müşteri diğerinin veritabanına bağlanamaz. Şifreler ekrana yazılmaz.
set -euo pipefail
cd "$(dirname "$0")/.."

usage() { sed -n '2,12p' "$0"; exit 1; }
die() { echo "HATA: $1" >&2; exit 1; }

SLUG="${1:-}"
[[ -n "$SLUG" && "$SLUG" != --* ]] || usage
shift
UI_DOMAIN="" API_DOMAIN="" UI_PORT="" API_PORT="" CHAT_ID=""
while (( $# > 0 )); do
  case "$1" in
    --ui-domain) UI_DOMAIN="${2:?--ui-domain değer ister}"; shift 2 ;;
    --api-domain) API_DOMAIN="${2:?--api-domain değer ister}"; shift 2 ;;
    --ui-port) UI_PORT="${2:?--ui-port değer ister}"; shift 2 ;;
    --api-port) API_PORT="${2:?--api-port değer ister}"; shift 2 ;;
    --telegram-chat-id) CHAT_ID="${2:?--telegram-chat-id değer ister}"; shift 2 ;;
    *) usage ;;
  esac
done

[[ "$SLUG" =~ ^[a-z][a-z0-9-]{1,29}$ ]] || die "müşteri adı küçük harf, rakam ve tireden oluşmalı (2-30 karakter)"
[[ "$SLUG" != "estok" ]] || die "'estok' öneki demo kurulumuna ayrılmış"
for domain in "$UI_DOMAIN" "$API_DOMAIN"; do
  [[ "$domain" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] || die "geçersiz alan adı: '$domain'"
done
[[ "$UI_DOMAIN" != "$API_DOMAIN" ]] || die "arayüz ve API alan adı farklı olmalı"
for port in "$UI_PORT" "$API_PORT"; do
  [[ "$port" =~ ^[0-9]{4,5}$ ]] && (( port >= 1024 && port <= 65535 )) || die "geçersiz port: '$port'"
  [[ "$port" != 8080 && "$port" != 8081 ]] || die "8080/8081 demo kurulumunda kullanılıyor"
done
[[ "$UI_PORT" != "$API_PORT" ]] || die "arayüz ve API portu farklı olmalı"

DIR="customers/$SLUG"
PROJECT="glastok-$SLUG"
[[ ! -e "$DIR" ]] || die "$DIR zaten var"

# Başka bir müşteriyle port / alan adı çakışması
for other in customers/*/.env; do
  [[ -f "$other" ]] || continue
  for port in "$UI_PORT" "$API_PORT"; do
    grep -qE "^(UI_PORT|API_PORT)=${port}$" "$other" && die "port $port başka bir müşteride kullanılıyor ($other)"
  done
  grep -qE "^(UI_DOMAIN|API_DOMAIN)=(${UI_DOMAIN//./\\.}|${API_DOMAIN//./\\.})$" "$other" \
    && die "alan adı başka bir müşteride kullanılıyor ($other)"
done
if command -v docker >/dev/null 2>&1; then
  docker ps -a --format '{{.Names}}' | grep -qE "^${SLUG}-(sqlserver|api|blazor)$" \
    && die "bu önekle konteyner zaten var: ${SLUG}-*"
  docker volume ls --format '{{.Name}}' | grep -q "^${PROJECT}_" \
    && die "bu projenin volume'leri zaten var: ${PROJECT}_*"
fi
# Portu dinleyen bir süreç var mı (ss/netstat gerektirmez).
for port in "$UI_PORT" "$API_PORT"; do
  if (exec 3<>"/dev/tcp/127.0.0.1/$port") 2>/dev/null; then
    die "port $port bu sunucuda kullanımda"
  fi
done

random() { head -c 64 /dev/urandom | base64 | tr -d '/+=\n' | cut -c1-"$1"; }
# SQL Server ve uygulama şifre kuralları: büyük/küçük harf, rakam, özel karakter.
strong() { printf '%sAa1!' "$(random 24)"; }

umask 077
mkdir -p "$DIR/backups"
cat > "$DIR/.env" <<ENV
# GlaStok müşteri kurulumu: $SLUG ($(date +%Y-%m-%d)). SIRDIR: chmod 600, git'e girmez, paylaşmayın.
COMPOSE_PROJECT_NAME=$PROJECT
CONTAINER_PREFIX=$SLUG
API_ENV_FILE=$DIR/api.env
BACKUP_HOST_DIR=./$DIR/backups
UI_DOMAIN=$UI_DOMAIN
API_DOMAIN=$API_DOMAIN
UI_PORT=$UI_PORT
API_PORT=$API_PORT
CORS_ORIGIN_0=https://$UI_DOMAIN
CORS_ORIGIN_1=https://$API_DOMAIN
CORS_ORIGIN_2=https://$UI_DOMAIN
SA_PASSWORD=$(strong)
JWT_SECRET_KEY=$(head -c 48 /dev/urandom | base64 | tr -d '\n')
ADMIN_PASSWORD=$(strong)
APP_DB_USER=estok_app
APP_DB_PASSWORD=$(strong)
ENABLE_AUTO_MIGRATION=false
OPS_ALERT_TELEGRAM_CHAT_ID=$CHAT_ID
ENV
chmod 600 "$DIR/.env"

# API konteynerine yalnızca bu dosya geçer (env_file). SA/uygulama DB şifreleri burada yok:
# API en az yetkili kullanıcıyla bağlanır, ele geçirilse bile SA şifresini göremez (GÜV-12).
cat > "$DIR/api.env" <<ENV
# GlaStok müşteri kurulumu: $SLUG — API uygulama ayarları. SIRDIR: chmod 600.
TELEGRAM_BOT_TOKEN=
# AutoMapper__LicenseKey=
# QuestPdf__License=Community
ENV
chmod 600 "$DIR/api.env"

cat > "$DIR/glastok.sh" <<WRAPPER
#!/usr/bin/env bash
# GlaStok müşteri kurulumu: $SLUG (scripts/provision-customer.sh üretti).
#   install        ilk kurulum: imajlar, SQL, migration, uygulama DB kullanıcısı, başlatma
#   compose ...    docker compose (bu müşterinin projesi): up -d, ps, logs api, down ...
#   migrate        yedek + migration (güncellemelerde, uygulamayı başlatmadan önce)
#   backup | restore <dosya> [...] | health | init-db-user
set -euo pipefail
cd "\$(dirname "\$0")/../.."
export ENV_FILE="$DIR/.env" COMPOSE_OVERLAY=docker-compose.customer.yml
COMPOSE=(docker compose --env-file "\$ENV_FILE" -f docker-compose.prod.yml -f docker-compose.customer.yml)
read_env() { grep -E "^\$1=" "\$ENV_FILE" | tail -n 1 | cut -d= -f2-; }
# Uyarı/yedek script'leri Telegram token'ını müşterinin api.env'sinden alır.
TELEGRAM_BOT_TOKEN="\$(grep -E "^TELEGRAM_BOT_TOKEN=" "$DIR/api.env" | tail -n 1 | cut -d= -f2- || true)"
export TELEGRAM_BOT_TOKEN

init_db_user() {
  # Şifreler komut satırına yazılmaz: sqlcmd betik değişkenlerini ortamdan okur.
  SQLCMDPASSWORD="\$(read_env SA_PASSWORD)" APP_DB_PASSWORD="\$(read_env APP_DB_PASSWORD)" \\
    docker exec -i -e SQLCMDPASSWORD -e APP_DB_PASSWORD ${SLUG}-sqlserver \\
    /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b < scripts/init-db-user.sql
}

case "\${1:-}" in
  compose) shift; exec "\${COMPOSE[@]}" "\$@" ;;
  install)
    "\${COMPOSE[@]}" build
    "\${COMPOSE[@]}" up -d sqlserver
    for _ in \$(seq 1 60); do
      [[ "\$(docker inspect -f '{{.State.Health.Status}}' ${SLUG}-sqlserver 2>/dev/null)" == healthy ]] && break
      sleep 5
    done
    SKIP_BACKUP=1 bash scripts/migrate.sh
    init_db_user
    "\${COMPOSE[@]}" up -d
    echo "Kurulum tamam. Admin şifresi: $DIR/.env (ADMIN_PASSWORD). Reverse proxy:"
    echo "  https://$UI_DOMAIN  -> http://127.0.0.1:$UI_PORT (WebSocket açık)"
    echo "  https://$API_DOMAIN -> http://127.0.0.1:$API_PORT" ;;
  migrate) exec bash scripts/migrate.sh ;;
  backup) exec bash scripts/backup.sh ;;
  restore) shift; exec bash scripts/restore.sh "\$@" ;;
  health) exec bash scripts/health-alert.sh ;;
  init-db-user) init_db_user ;;
  *) sed -n '2,6p' "\$0"; exit 1 ;;
esac
WRAPPER
chmod 700 "$DIR/glastok.sh"

echo "Müşteri hazır: $DIR (compose projesi $PROJECT, konteynerler ${SLUG}-*)"
echo "Sonraki adımlar:"
echo "  1. DNS: $UI_DOMAIN ve $API_DOMAIN → bu sunucu"
echo "  2. bash $DIR/glastok.sh install"
echo "  3. Reverse proxy (Plesk/nginx): $UI_DOMAIN → 127.0.0.1:$UI_PORT (WebSocket), $API_DOMAIN → 127.0.0.1:$API_PORT"
echo "  4. Cron: */5 * * * * bash $PWD/$DIR/glastok.sh health; günlük: bash $PWD/$DIR/glastok.sh backup"
echo "Şifreler $DIR/.env içinde (ekrana yazılmadı)."
