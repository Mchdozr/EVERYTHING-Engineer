#!/usr/bin/env bash
# GlaStok sağlık / disk / yedek kontrolü ve Telegram uyarısı (OPS-20). Cron ile 5 dakikada bir:
#   */5 * * * * cd /opt/GlastokDemo/GLASTOKDEMO && ./scripts/health-alert.sh >> /var/log/estok-health.log 2>&1
#
# Kontroller: konteynerler çalışıyor ve sağlıklı mı, API ve Blazor /health 200 mü, disk doluluğu,
# en yeni doğrulanmış yedeğin yaşı. Sorun durumu değişince bir kez uyarı, düzelince "düzeldi" gönderir
# (her 5 dakikada aynı mesaj gelmez).
#
# Ortam (.env veya cron satırı):
#   OPS_ALERT_TELEGRAM_CHAT_ID   uyarıların gideceği sohbet (TELEGRAM_BOT_TOKEN .env'den okunur)
#   HEALTH_DISK_MAX_PERCENT=85   disk eşiği
#   HEALTH_BACKUP_MAX_HOURS=26   en yeni yedeğin en fazla yaşı (0 = kontrol etme)
set -uo pipefail
cd "$(dirname "$0")/.."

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

CHAT_ID="${OPS_ALERT_TELEGRAM_CHAT_ID:-$(read_env OPS_ALERT_TELEGRAM_CHAT_ID || true)}"
TOKEN="${TELEGRAM_BOT_TOKEN:-$(read_env TELEGRAM_BOT_TOKEN || true)}"
DISK_MAX="${HEALTH_DISK_MAX_PERCENT:-85}"
BACKUP_MAX_HOURS="${HEALTH_BACKUP_MAX_HOURS:-26}"
PREFIX="${CONTAINER_PREFIX:-$(read_env CONTAINER_PREFIX || echo estok)}"
BACKUP_DIR="${BACKUP_HOST_DIR:-$(read_env BACKUP_HOST_DIR || echo backups)}"
# Müşteri başına ayrı durum dosyası (ÜRN-06); demo için eski yol korunur.
if [[ "$PREFIX" == "estok" ]]; then
  STATE_FILE="${HEALTH_STATE_FILE:-/var/tmp/glastok-health.state}"
else
  STATE_FILE="${HEALTH_STATE_FILE:-/var/tmp/glastok-health-${PREFIX}.state}"
fi

problems=()

for container in "${PREFIX}-sqlserver" "${PREFIX}-api" "${PREFIX}-blazor"; do
  status=$(docker inspect -f '{{.State.Status}}{{if .State.Health}}/{{.State.Health.Status}}{{end}}' "$container" 2>/dev/null) \
    || status="yok"
  status="${status//[$'\r\n ']/}"
  case "$status" in
    running|running/healthy) ;;
    running/starting) ;;
    *) problems+=("$container: $status") ;;
  esac
done

docker exec "${PREFIX}-api" curl -fsS -m 5 -o /dev/null http://127.0.0.1:8080/health 2>/dev/null \
  || problems+=("API /health yanıt vermiyor")
docker exec "${PREFIX}-blazor" curl -fsS -m 5 -o /dev/null http://127.0.0.1:8081/health 2>/dev/null \
  || problems+=("Blazor /health yanıt vermiyor")

docker_root=$(docker info -f '{{.DockerRootDir}}' 2>/dev/null || echo /var/lib/docker)
for path in / "$docker_root"; do
  used=$(df -P "$path" 2>/dev/null | awk 'NR==2 {gsub("%", "", $5); print $5}')
  if [[ -n "$used" && "$used" -ge "$DISK_MAX" ]]; then
    problems+=("disk $path %$used dolu (eşik %$DISK_MAX)")
  fi
done

if [[ "$BACKUP_MAX_HOURS" -gt 0 ]]; then
  newest=$(ls -1t "$BACKUP_DIR"/estokdemo_*.bak 2>/dev/null | head -n 1 || true)
  if [[ -z "$newest" ]]; then
    problems+=("hiç yedek yok ($BACKUP_DIR)")
  else
    age_hours=$(( ( $(date +%s) - $(stat -c %Y "$newest") ) / 3600 ))
    if [[ "$age_hours" -ge "$BACKUP_MAX_HOURS" ]]; then
      problems+=("en yeni yedek $age_hours saatlik ($(basename "$newest"))")
    fi
  fi
fi

send() {
  [[ -n "$CHAT_ID" && -n "$TOKEN" ]] || { echo "UYARI: Telegram ayarı yok, mesaj gönderilmedi: $1"; return 0; }
  curl -fsS -m 15 "https://api.telegram.org/bot${TOKEN}/sendMessage" \
    --data-urlencode "chat_id=${CHAT_ID}" \
    --data-urlencode "text=$1" >/dev/null || echo "UYARI: Telegram gönderimi başarısız"
}

current=$(printf '%s\n' "${problems[@]:-}" | sort | tr '\n' ';')
previous=$(cat "$STATE_FILE" 2>/dev/null || true)
timestamp=$(date '+%Y-%m-%d %H:%M')

if (( ${#problems[@]} > 0 )); then
  echo "$timestamp SORUN: ${problems[*]}"
  if [[ "$current" != "$previous" ]]; then
    send "GlaStok ${PREFIX} ($(hostname)) SORUN: $(printf '%s; ' "${problems[@]}")"
    printf '%s' "$current" > "$STATE_FILE"
  fi
  exit 1
fi

echo "$timestamp tamam"
if [[ -n "$previous" ]]; then
  send "GlaStok ${PREFIX} ($(hostname)) düzeldi: tüm kontroller tamam."
  rm -f "$STATE_FILE"
fi
