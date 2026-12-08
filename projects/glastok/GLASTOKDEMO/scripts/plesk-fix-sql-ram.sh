#!/bin/bash
set -euo pipefail
cd /opt/GlastokDemo/GLASTOKDEMO

# 4G swap (SQL Server + Plesk + .NET için)
if ! swapon --show | grep -q swapfile; then
  if [ ! -f /swapfile ]; then
    fallocate -l 4G /swapfile 2>/dev/null || dd if=/dev/zero of=/swapfile bs=1M count=4096
    chmod 600 /swapfile
    mkswap /swapfile
  fi
  swapon /swapfile
  grep -q '/swapfile' /etc/fstab || echo '/swapfile swap swap defaults 0 0' >> /etc/fstab
fi
swapon --show
free -h

# SQL'e biraz daha RAM; API/Blazor limitlerini sıkı tut
cat > docker-compose.plesk.yml << 'EOF'
services:
  sqlserver:
    mem_limit: 2048m
    environment:
      MSSQL_MEMORY_LIMIT_MB: "1536"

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
    environment:
      ApiSettings__BaseUrl: http://api:8080

  caddy:
    profiles:
      - never
EOF

ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml up -d
echo "Waiting for SQL..."
sleep 20
SA_PASSWORD=$(grep '^SA_PASSWORD=' .env | cut -d= -f2-)
docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA_PASSWORD" -C -Q "SELECT @@VERSION" || true
docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml restart api
sleep 30
docker ps -a --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
docker logs estok-api --tail 40
