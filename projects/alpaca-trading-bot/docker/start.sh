#!/bin/sh
set -e
mkdir -p /data
dotnet /app/worker/TradingBot.Worker.dll &
cd /app/web
exec dotnet TradingBot.Web.dll --urls "http://0.0.0.0:${PORT:-8080}"
