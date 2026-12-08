#!/bin/bash
# Canlı ortam: main branch kodunu çekip tüm prod stack'i yeniden derler.
# Sunucuda: cd /opt/GlastokDemo/GLASTOKDEMO && bash scripts/deploy-prod.sh
set -euo pipefail
cd "$(dirname "$0")/.."

echo "=== GlaStok production deploy ==="
git pull origin main || true
mkdir -p backups
# OPS-03: SQL Server konteyneri uid 10001 ile yazar; root sahipli klasöre yedek alınamıyordu (hata 3201).
chown 10001:0 backups 2>/dev/null || echo "UYARI: backups sahipliği 10001'e verilemedi; yedek alınamayabilir."
chmod +x scripts/*.sh 2>/dev/null || true

# Plesk/nginx host: Caddy kapalı, localhost 8080/8081
if [ -f docker-compose.plesk.yml ]; then
  echo "Using Plesk overlay (no Caddy)"
  # Bu sürüm SecurityStamp ve miktar kolonlarını eklemeden açılırsa giriş çalışmaz.
  ENABLE_AUTO_MIGRATION="${ENABLE_AUTO_MIGRATION:-true}" \
    docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d --build
  docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml ps
else
  docker compose -f docker-compose.prod.yml up -d --build
  docker compose -f docker-compose.prod.yml ps
fi
echo "=== Deploy finished ==="
