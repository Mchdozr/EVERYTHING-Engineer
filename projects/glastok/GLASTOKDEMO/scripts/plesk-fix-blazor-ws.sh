#!/usr/bin/env bash
# Fix Blazor Server on Plesk (demo.glastok.com).
#
# Root causes (2026-09-01):
#   1) Comodo WAF 403 on /_blazor (rules 243420 / 217200 — SignalR body bytes 0-31)
#   2) Plesk nginx `proxy_hide_header upgrade` + 90s timeout → WS handshake HTTP 200,
#      Long Polling upstream timeout
#
# Fix:
#   - WAF off only for the demo UI domain (API WAF remains unchanged)
#   - conf/vhost_nginx.conf with location ^~ /_blazor → 127.0.0.1:8081 (WS headers)
#   - Apache RewriteCond Upgrade=websocket for /_blazor (fallback path)
set -euo pipefail

DEMO_DOMAIN="${DEMO_DOMAIN:-demo.glastok.com}"
API_DOMAIN="${API_DOMAIN:-api.demo.glastok.com}"
SYS_DEMO="/var/www/vhosts/system/${DEMO_DOMAIN}/conf"
SYS_API="/var/www/vhosts/system/${API_DOMAIN}/conf"

echo "==> Demo WAF off; API WAF unchanged"
# Plesk CLI does not reliably persist a path/rule-only exception across repairs.
# Reapplying the same domain state is idempotent; never weaken the API domain.
plesk bin domain --update-web-app-firewall "$DEMO_DOMAIN" -waf-rule-engine off

echo "==> Write ${SYS_DEMO}/vhost_nginx.conf"
cat > "${SYS_DEMO}/vhost_nginx.conf" <<'EOF'
gzip on;
gzip_vary on;
gzip_proxied any;
gzip_types text/css application/javascript application/json image/svg+xml;

# Blazor SignalR — direct to Kestrel (bypass Apache hide-upgrade + 90s timeout)
location ^~ /_blazor {
    proxy_pass http://127.0.0.1:8081;
    proxy_http_version 1.1;
    proxy_set_header Host $host;
    proxy_set_header X-Real-IP $remote_addr;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection "upgrade";
    proxy_cache_bypass $http_upgrade;
    proxy_buffering off;
    proxy_read_timeout 3600s;
    proxy_send_timeout 3600s;
}
EOF

# Do NOT put location / in API vhost_nginx.conf — duplicates Plesk-generated location /
rm -f "${SYS_API}/vhost_nginx.conf"

echo "==> Apache WebSocket rewrite + HTTP proxy"
cat > "${SYS_DEMO}/vhost.conf" <<'EOF'
ProxyRequests Off
ProxyPreserveHost On
RewriteEngine On
RewriteCond %{HTTP:Upgrade} =websocket [NC]
RewriteRule ^/_blazor(.*)$ ws://127.0.0.1:8081/_blazor$1 [P,L]
ProxyPass / http://127.0.0.1:8081/
ProxyPassReverse / http://127.0.0.1:8081/
ProxyTimeout 3600
EOF
cp "${SYS_DEMO}/vhost.conf" "${SYS_DEMO}/vhost_ssl.conf"

cat > "${SYS_API}/vhost.conf" <<'EOF'
ProxyRequests Off
ProxyPreserveHost On
ProxyPass / http://127.0.0.1:8080/
ProxyPassReverse / http://127.0.0.1:8080/
ProxyTimeout 120
EOF
cp "${SYS_API}/vhost.conf" "${SYS_API}/vhost_ssl.conf"

# Keep panel DB in sync so future repairs don't wipe Apache directives
DEMO_ID=$(plesk db -Ne "SELECT id FROM domains WHERE name='${DEMO_DOMAIN}'")
API_ID=$(plesk db -Ne "SELECT id FROM domains WHERE name='${API_DOMAIN}'")
plesk db -Ne "INSERT IGNORE INTO WebServerSettings (id) VALUES (${DEMO_ID}), (${API_ID})" >/dev/null

upsert() {
  local id="$1" name="$2" file="$3"
  local esc
  esc=$(sed "s/\\\\/\\\\\\\\/g; s/'/\\\\'/g" "$file")
  local exists
  exists=$(plesk db -Ne "SELECT COUNT(1) FROM WebServerSettingsParameters WHERE webServerSettingsId=${id} AND name='${name}'")
  if [[ "$exists" == "0" ]]; then
    plesk db -e "INSERT INTO WebServerSettingsParameters (webServerSettingsId, name, value) VALUES (${id}, '${name}', '${esc}')"
  else
    plesk db -e "UPDATE WebServerSettingsParameters SET value='${esc}' WHERE webServerSettingsId=${id} AND name='${name}'"
  fi
}
upsert "$DEMO_ID" "additionalApacheHttpSettings" "${SYS_DEMO}/vhost.conf"
upsert "$DEMO_ID" "additionalApacheHttpsSettings" "${SYS_DEMO}/vhost_ssl.conf"
upsert "$API_ID" "additionalApacheHttpSettings" "${SYS_API}/vhost.conf"
upsert "$API_ID" "additionalApacheHttpsSettings" "${SYS_API}/vhost_ssl.conf"

echo "==> Rebuild web configs"
plesk repair web "$DEMO_DOMAIN" -y
plesk repair web "$API_DOMAIN" -y
nginx -t

echo "==> Smoke"
curl -fsS -o /dev/null -w "login:%{http_code}\n" "https://${DEMO_DOMAIN}/login"

negotiate_body=$(mktemp)
ws_headers=$(mktemp)
trap 'rm -f "$negotiate_body" "$ws_headers"' EXIT

negotiate_status=$(curl --silent --show-error --output "$negotiate_body" \
  --write-out "%{http_code}" -X POST \
  -H "Content-Type: text/plain;charset=UTF-8" -H "Content-Length: 0" \
  "https://${DEMO_DOMAIN}/_blazor/negotiate?negotiateVersion=1")
if [[ "$negotiate_status" != "200" ]]; then
  echo "ERROR: negotiate expected HTTP 200, got ${negotiate_status}" >&2
  exit 1
fi

if command -v jq >/dev/null 2>&1; then
  connection_token=$(jq -er '.connectionToken | strings | select(length > 0)' "$negotiate_body")
  encoded_token=$(printf '%s' "$connection_token" | jq -sRr @uri)
elif command -v python3 >/dev/null 2>&1; then
  connection_token=$(python3 - "$negotiate_body" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as stream:
    token = json.load(stream).get("connectionToken")
if not isinstance(token, str) or not token:
    raise SystemExit("connectionToken missing")
print(token)
PY
)
  encoded_token=$(python3 -c 'import sys, urllib.parse; print(urllib.parse.quote(sys.argv[1], safe=""))' "$connection_token")
else
  echo "ERROR: SignalR smoke requires jq or python3 for strict JSON validation" >&2
  exit 1
fi
echo "negotiate:200 connectionToken:valid"

set +e
ws_status=$(curl --silent --show-error --http1.1 --max-time 5 \
  --output /dev/null --dump-header "$ws_headers" --write-out "%{http_code}" \
  -H "Connection: Upgrade" -H "Upgrade: websocket" \
  -H "Sec-WebSocket-Version: 13" -H "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==" \
  -H "Sec-WebSocket-Protocol: blazorpack" \
  "https://${DEMO_DOMAIN}/_blazor?id=${encoded_token}")
ws_curl_status=$?
set -e

if [[ "$ws_status" != "101" ]]; then
  echo "ERROR: websocket expected HTTP 101, got ${ws_status:-000} (curl=${ws_curl_status})" >&2
  exit 1
fi
if ! grep -Eiq '^Upgrade:[[:space:]]*websocket[[:space:]]*$' "$ws_headers"; then
  echo "ERROR: websocket HTTP 101 response lacks Upgrade: websocket" >&2
  exit 1
fi
if ! grep -Eiq '^Sec-WebSocket-Protocol:[[:space:]]*blazorpack[[:space:]]*$' "$ws_headers"; then
  echo "ERROR: websocket HTTP 101 response lacks blazorpack protocol" >&2
  exit 1
fi
echo "ws:101 connectionToken:accepted"

curl -fsS -o /dev/null -w "api-health:%{http_code}\n" "https://${API_DOMAIN}/health"
grep -n "vhost_nginx\|_blazor" "${SYS_DEMO}/nginx.conf" | head -10 || true
echo "DONE — hard refresh https://${DEMO_DOMAIN}/login (prod password = server .env ADMIN_PASSWORD)"
