#!/bin/bash
# DNS A kayıtları <PROD_SERVER_IP> olduktan sonra çalıştır.
set -euo pipefail
plesk bin extension --exec letsencrypt cli.php -d demo.glastok.com -m admin@ledajans.com
plesk bin extension --exec letsencrypt cli.php -d api.demo.glastok.com -m admin@ledajans.com
echo LE_DONE
curl -fsSI https://demo.glastok.com/ | head -15 || true
curl -fsSI https://api.demo.glastok.com/health | head -15 || true
