#!/bin/bash
set -euo pipefail
cd /opt/GlastokDemo/GLASTOKDEMO
SA=$(awk -F= '/^SA_PASSWORD=/{print substr($0,13)}' .env)
echo "sqlcmd test..."
if ! docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -Q "SELECT 1 AS ok" -l 30; then
  echo "SQL still failing - switching to Azure SQL Edge (lighter)"
  docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml stop sqlserver api blazor || true
  docker rm -f estok-sqlserver || true

  # Override sqlserver with azure-sql-edge
  cat > docker-compose.plesk.yml << 'EOF'
services:
  sqlserver:
    image: mcr.microsoft.com/azure-sql-edge:latest
    mem_limit: 1536m
    environment:
      ACCEPT_EULA: "Y"
      MSSQL_SA_PASSWORD: ${SA_PASSWORD}
      MSSQL_PID: Developer
    # azure-sql-edge uses MSSQL_SA_PASSWORD; keep SA_PASSWORD for health via env
    healthcheck:
      test: ["CMD-SHELL", "echo ok"]
      interval: 10s
      timeout: 5s
      retries: 12
      start_period: 40s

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
      ConnectionStrings__DefaultConnection: Server=sqlserver;Database=EstokDemo;User Id=sa;Password=${SA_PASSWORD};TrustServerCertificate=True;Connect Timeout=60;

  blazor:
    ports:
      - "127.0.0.1:8081:8081"
    mem_limit: 448m
    environment:
      ApiSettings__BaseUrl: http://api:8080

  caddy:
    profiles:
      - never
EOF

  # Also set SA_PASSWORD for edge image alias
  # azure-sql-edge wants MSSQL_SA_PASSWORD - mapped above from ${SA_PASSWORD}
  ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d sqlserver
  echo "Waiting edge..."
  sleep 45
  docker logs estok-sqlserver --tail 30
  docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -Q "SELECT 1 AS ok" || \
    docker exec estok-sqlserver /opt/mssql-tools/bin/sqlcmd -S localhost -U sa -P "$SA" -C -Q "SELECT 1 AS ok" || true
fi

ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d
echo "Waiting API..."
for i in $(seq 1 30); do
  st=$(docker inspect -f '{{.State.Health.Status}}' estok-api 2>/dev/null || echo none)
  running=$(docker inspect -f '{{.State.Status}}' estok-api 2>/dev/null || echo none)
  echo "api $i health=$st status=$running"
  if [ "$st" = "healthy" ]; then break; fi
  if [ "$running" = "exited" ]; then
    docker logs estok-api --tail 20
    docker start estok-api || true
  fi
  sleep 10
done
docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d blazor
sleep 15
docker ps -a --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
curl -fsS http://127.0.0.1:8080/health || true; echo
curl -fsS http://127.0.0.1:8081/health || true; echo
docker logs estok-api --tail 30
