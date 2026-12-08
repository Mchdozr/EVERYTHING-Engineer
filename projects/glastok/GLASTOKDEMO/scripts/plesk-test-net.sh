#!/bin/bash
set -euo pipefail
cd /opt/GlastokDemo/GLASTOKDEMO
SA=$(awk -F= '/^SA_PASSWORD=/{print substr($0,13)}' .env)
echo "SA_LEN=${#SA}"
echo "=== from sqlserver localhost ==="
docker exec estok-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA" -C -l 15 -Q "SELECT 1" || echo FAIL_LOCAL
echo "=== from temp container to sqlserver hostname ==="
docker run --rm --network glastokdemo_estok-network mcr.microsoft.com/mssql/server:2022-latest \
  /opt/mssql-tools18/bin/sqlcmd -S sqlserver -U sa -P "$SA" -C -l 30 -Q "SELECT 1 AS remote_ok" || echo FAIL_REMOTE
echo "=== api env conn (password redacted) ==="
docker inspect estok-api --format '{{range .Config.Env}}{{println .}}{{end}}' | grep -E 'Connection|SA_|JWT' | sed 's/Password=[^;]*/Password=***/g' | sed 's/SA_PASSWORD=.*/SA_PASSWORD=***/' | sed 's/JWT_SECRET_KEY=.*/JWT_SECRET_KEY=***/'
echo "=== sql stats ==="
docker stats --no-stream
free -h
