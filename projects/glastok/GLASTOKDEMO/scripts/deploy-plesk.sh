#!/bin/bash
# Plesk sunucu: /opt/GlastokDemo/GLASTOKDEMO içinde çalıştır.
set -euo pipefail
cd "$(dirname "$0")/.."

echo "=== GlaStok Plesk deploy ==="
git pull origin main
mkdir -p backups
# OPS-03: SQL Server konteyneri uid 10001 ile yazar; root sahipli klasöre yedek alınamıyordu (hata 3201).
chown 10001:0 backups 2>/dev/null || echo "UYARI: backups sahipliği 10001'e verilemedi; yedek alınamayabilir."
ENABLE_AUTO_MIGRATION="${ENABLE_AUTO_MIGRATION:-true}" \
  docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d --build
install -m 0644 scripts/plesk-vhost-nginx.conf \
  /var/www/vhosts/system/demo.glastok.com/conf/vhost_nginx.conf
plesk repair web demo.glastok.com -y
nginx -t
docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml ps
echo "=== Deploy finished ==="
echo "UI : http://127.0.0.1:8081  (Plesk: demo.glastok.com)"
echo "API: http://127.0.0.1:8080  (Plesk: api.demo.glastok.com)"
