#!/usr/bin/env bash
# GlaStok veritabanı migration'ı — deploy sırasında, uygulama başlatılmadan önce çalıştırın.
# Sıra: doğrulanmış yedek → migration (yetkili bağlantıyla, tek seferlik konteyner) → doğrulama.
#   bash scripts/migrate.sh
#
# Migration, API imajının MIGRATE_ONLY=true modunda çalışır: şema güncellenir, admin hazırlanır ve
# konteyner çıkar. Bağlantı sa ile kurulur; sürekli çalışan API ise .env'deki APP_DB_USER (en az
# yetkili kullanıcı, scripts/init-db-user.sql) ile bağlanabilir (GÜV-12).
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ -n "${ENV_FILE:-}" ]]; then
  # ÜRN-06: müşteri kurulumu — müşterinin .env'si ve compose projesi (customers/<müşteri>/glastok.sh).
  COMPOSE=(docker compose --env-file "$ENV_FILE" -f docker-compose.prod.yml -f "${COMPOSE_OVERLAY:-docker-compose.customer.yml}")
else
  COMPOSE=(docker compose -f docker-compose.prod.yml)
  if [[ -f docker-compose.plesk.yml ]]; then
    COMPOSE+=(-f docker-compose.plesk.yml)
  fi
fi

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

SA_PASSWORD="${SA_PASSWORD:-$(read_env SA_PASSWORD || true)}"
[[ -n "$SA_PASSWORD" ]] || { echo "HATA: SA_PASSWORD bulunamadı (.env)" >&2; exit 1; }

echo "=== 1/3 Yedek ==="
if [[ "${SKIP_BACKUP:-}" == "1" ]]; then
  echo "İlk kurulum: yedeklenecek veritabanı yok, yedek atlandı (SKIP_BACKUP=1)."
else
  bash scripts/backup.sh
fi

echo "=== 2/3 Migration (MIGRATE_ONLY) ==="
# Bağlantı dizesi komut satırına yazılmaz; ortamdan aktarılır (-e ADI).
export ConnectionStrings__DefaultConnection="Server=sqlserver;Database=EstokDemo;User Id=sa;Password=${SA_PASSWORD};TrustServerCertificate=True;"
"${COMPOSE[@]}" run --rm --no-deps \
  -e MIGRATE_ONLY=true \
  -e ConnectionStrings__DefaultConnection \
  api

PREFIX="${CONTAINER_PREFIX:-$(read_env CONTAINER_PREFIX || echo estok)}"

echo "=== 3/3 Doğrulama ==="
export SQLCMDPASSWORD="$SA_PASSWORD"
SQLCMD=/opt/mssql-tools18/bin/sqlcmd
docker exec -e SQLCMDPASSWORD "${PREFIX}-sqlserver" test -x "$SQLCMD" 2>/dev/null || SQLCMD=/opt/mssql-tools/bin/sqlcmd
docker exec -e SQLCMDPASSWORD "${PREFIX}-sqlserver" "$SQLCMD" -S localhost -U sa -C -b -h -1 -W \
  -Q "SET NOCOUNT ON; SELECT TOP 1 MigrationId FROM EstokDemo.dbo.__EFMigrationsHistory ORDER BY MigrationId DESC" \
  || echo "UYARI: son migration okunamadı (sqlcmd yok olabilir)"

echo "Migration tamamlandı. Şimdi uygulamayı başlatın: ${COMPOSE[*]} up -d"
