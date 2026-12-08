#!/bin/bash
cd /opt/GlastokDemo/GLASTOKDEMO
echo '=== sql logs ==='
docker logs estok-sqlserver --tail 60 2>&1
echo '=== inspect ==='
docker inspect estok-sqlserver --format 'Health={{.State.Health.Status}} OOM={{.State.OOMKilled}} Status={{.State.Status}}'
echo '=== stats ==='
docker stats --no-stream
echo '=== sqlcmd ==='
SA=$(awk -F= '/^SA_PASSWORD=/{print substr($0,13)}' .env)
echo "SA_LEN=${#SA}"
docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -Q "SELECT 1 AS ok" 2>&1 | tail -20
echo '=== healthcheck cmd ==='
docker inspect estok-sqlserver --format '{{json .Config.Healthcheck}}'
echo
echo '=== dmesg oom ==='
dmesg | grep -iE 'oom|killed|sql' | tail -10 || true
