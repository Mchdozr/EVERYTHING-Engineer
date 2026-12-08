#!/bin/bash
# Canlı API: repodaki son kodu çekip yalnızca api servisini yeniden derler ve başlatır.
# Sunucuda GLASTOKDEMO kökünden: bash scripts/deploy-prod-api.sh
set -euo pipefail
cd "$(dirname "$0")/.."
git pull origin main
docker compose -f docker-compose.prod.yml up -d --build api
echo "OK: api yenilendi. Log: docker compose -f docker-compose.prod.yml logs -f --tail=100 api"
