#!/bin/bash
set -euo pipefail
cd /opt/GlastokDemo/GLASTOKDEMO

cat > docker-compose.plesk.yml << 'EOF'
services:
  sqlserver:
    mem_limit: 2048m

  api:
    ports:
      - "127.0.0.1:8080:8080"
    mem_limit: 640m
    healthcheck:
      start_period: 180s
    environment:
      Cors__AllowedOrigins__0: https://demo.glastok.com
      Cors__AllowedOrigins__1: https://api.demo.glastok.com
      Cors__AllowedOrigins__2: https://glastok.com
      Cors__AllowedOrigins__3: https://www.glastok.com

  blazor:
    ports:
      - "127.0.0.1:8081:8081"
    mem_limit: 448m
    depends_on:
      api:
        condition: service_healthy
    environment:
      ApiSettings__BaseUrl: http://api:8080

  caddy:
    profiles:
      - never
EOF

docker stop estok-api estok-blazor 2>/dev/null || true
docker start estok-sqlserver || true

echo "Waiting for SQL healthy..."
for i in $(seq 1 24); do
  st=$(docker inspect -f '{{.State.Health.Status}}' estok-sqlserver 2>/dev/null || echo none)
  echo "try $i: $st"
  if [ "$st" = "healthy" ]; then
    break
  fi
  sleep 10
done

SA=$(awk -F= '/^SA_PASSWORD=/{print substr($0,13)}' .env)
echo "Testing sqlcmd..."
docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -Q "SELECT 1 AS ok"

ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d

echo "Waiting for API healthy..."
for i in $(seq 1 36); do
  st=$(docker inspect -f '{{.State.Health.Status}}' estok-api 2>/dev/null || echo none)
  echo "api try $i: $st"
  if [ "$st" = "healthy" ]; then
    break
  fi
  # API crash-loop: restart once SQL is ready
  if [ "$st" = "unhealthy" ] || [ "$(docker inspect -f '{{.State.Status}}' estok-api)" = "exited" ]; then
    echo "restarting api..."
    docker start estok-api || docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d api
  fi
  sleep 10
done

docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d blazor
sleep 20
docker ps -a --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
echo '--- api logs ---'
docker logs estok-api --tail 40
echo '--- curl ---'
curl -fsS http://127.0.0.1:8080/health || true
echo
curl -fsS http://127.0.0.1:8081/health || true
echo
free -h
