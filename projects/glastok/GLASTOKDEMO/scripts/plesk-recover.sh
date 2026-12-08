#!/bin/bash
set -euo pipefail
cd /opt/GlastokDemo/GLASTOKDEMO

# OPS-16: bu script SQL Server volume'ünü (TÜM iş verisini) siler ve temiz kurulum yapar.
if [[ "${CONFIRM_DESTROY_DB:-}" != "glastokdemo_sqlserver_data" ]]; then
  echo "HATA: Bu script glastokdemo_sqlserver_data volume'ünü SİLER (tüm veri gider)."
  echo "Önce yedek alın: bash scripts/backup.sh"
  echo "Devam etmek için: CONFIRM_DESTROY_DB=glastokdemo_sqlserver_data bash scripts/plesk-recover.sh"
  exit 1
fi

# Swap kalıcı
grep -q '/swapfile' /etc/fstab || echo '/swapfile swap swap defaults 0 0' >> /etc/fstab
swapon /swapfile 2>/dev/null || true

# Edge'i bırak, temiz SQL Server volume
docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml down || true
docker rm -f estok-sqlserver estok-api estok-blazor 2>/dev/null || true
docker volume rm glastokdemo_sqlserver_data 2>/dev/null || true

cat > docker-compose.plesk.yml << 'EOF'
services:
  sqlserver:
    image: mcr.microsoft.com/mssql/server:2022-latest
    mem_limit: 1800m
    cpus: "1.5"
    healthcheck:
      test: ["CMD-SHELL", "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$SA_PASSWORD\" -Q \"SELECT 1\" -C -l 30 || exit 1"]
      interval: 15s
      timeout: 35s
      retries: 20
      start_period: 120s

  api:
    ports:
      - "127.0.0.1:8080:8080"
    mem_limit: 700m
    depends_on:
      sqlserver:
        condition: service_started
    healthcheck:
      start_period: 240s
    environment:
      Cors__AllowedOrigins__0: https://demo.glastok.com
      Cors__AllowedOrigins__1: https://api.demo.glastok.com
      Cors__AllowedOrigins__2: https://glastok.com
      Cors__AllowedOrigins__3: https://www.glastok.com
      ConnectionStrings__DefaultConnection: Server=sqlserver;Database=EstokDemo;User Id=sa;Password=${SA_PASSWORD};TrustServerCertificate=True;Connect Timeout=60;
      # Demo sunucusu overlay'i (OPS-16) — müşteri kurulumunda kaldırın.
      DEMO_INSTANCE: "true"
      FORCE_DEMO_SEED: ${FORCE_DEMO_SEED:-false}
      FORCE_DEMO_RESEED: ${FORCE_DEMO_RESEED:-false}

  blazor:
    ports:
      - "127.0.0.1:8081:8081"
    mem_limit: 500m
    depends_on:
      api:
        condition: service_started
    environment:
      ApiSettings__BaseUrl: http://api:8080

  caddy:
    profiles:
      - never
EOF

# Sadece SQL
ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d sqlserver

SA=$(awk -F= '/^SA_PASSWORD=/{print substr($0,13)}' .env)
echo "Waiting for sqlcmd (up to 4 min)..."
ok=0
for i in $(seq 1 24); do
  if docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -l 20 -Q "SELECT 1 AS ok" >/tmp/sqlok.txt 2>/tmp/sqlerr.txt; then
    echo "SQL OK at try $i"
    cat /tmp/sqlok.txt
    ok=1
    break
  fi
  echo "try $i failed: $(tail -1 /tmp/sqlerr.txt)"
  sleep 10
done

if [ "$ok" != "1" ]; then
  echo "SQL FAILED"
  docker logs estok-sqlserver --tail 40
  free -h
  exit 1
fi

# API sonra Blazor
ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d api
echo "Waiting for API health endpoint..."
for i in $(seq 1 36); do
  if curl -fsS http://127.0.0.1:8080/health >/dev/null 2>&1; then
    echo "API healthy at try $i"
    break
  fi
  st=$(docker inspect -f '{{.State.Status}}' estok-api)
  echo "api try $i status=$st"
  if [ "$st" = "exited" ]; then
    docker logs estok-api --tail 30
    docker start estok-api || true
  fi
  sleep 10
done

ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d blazor
sleep 20

docker ps -a --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
echo '--- health ---'
curl -fsS http://127.0.0.1:8080/health || echo API_FAIL
echo
curl -fsS http://127.0.0.1:8081/health || echo BLAZOR_FAIL
echo
free -h
docker logs estok-api --tail 20
