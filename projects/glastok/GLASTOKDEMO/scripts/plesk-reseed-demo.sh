#!/usr/bin/env bash
# Canlı demo'yu ledarabul kataloğu ve ~2 yıllık işlemlerle yeniden doldurur (admin korunur).
# Mevcut ürün, sipariş ve stok silinir. Bayrak container'da kalmasın diye seed bitince API yeniden kurulur.
# Kullanım (sunucuda, bu branch'te):
#   CONFIRM_DEMO_RESEED=yes bash scripts/plesk-reseed-demo.sh
set -euo pipefail
cd "$(dirname "$0")/.."

# OPS-16: ürün, sipariş, fatura ve stok verisini siler; yalnızca demo sunucusunda çalıştırın.
if [[ "${CONFIRM_DEMO_RESEED:-}" != "yes" ]]; then
  echo "HATA: Bu script tüm iş verisini silip demo verisi yükler (yalnızca demo.glastok.com)."
  echo "Devam etmek için: CONFIRM_DEMO_RESEED=yes bash scripts/plesk-reseed-demo.sh"
  exit 1
fi
if ! grep -q 'DEMO_INSTANCE: "true"' docker-compose.plesk.yml 2>/dev/null; then
  echo "HATA: docker-compose.plesk.yml demo overlay'i değil (DEMO_INSTANCE yok); API demo anahtarlarını reddeder."
  exit 1
fi

COMPOSE=(docker compose -f docker-compose.prod.yml)
if [[ -f docker-compose.plesk.yml ]]; then
  COMPOSE=(docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml)
fi

echo "==> Kaynak: $(git rev-parse --short HEAD) $(git log -1 --format=%s)"
test -f EstokDemo.API/SeedData/ledarabul-products.json

echo "==> API rebuild + tek seferlik FORCE_DEMO_RESEED"
FORCE_DEMO_SEED=true FORCE_DEMO_RESEED=true \
  "${COMPOSE[@]}" up -d --build --force-recreate api

echo "==> Seed bitene kadar bekleniyor (stok hareketleri en sonda yazılır)"
ready=0
for i in $(seq 1 180); do
  if docker logs estok-api 2>&1 | grep -q "Yıllık demo veriler başarıyla oluşturuldu"; then
    ready=1
    break
  fi
  if (( i % 6 == 0 )); then
    echo "... $(docker logs estok-api 2>&1 | grep -E 'ledarabul ürünü|sipariş ve|hata oluştu' | tail -1)"
  fi
  sleep 5
done
docker logs estok-api --tail 30 2>&1 | grep -E "ledarabul|sipariş ve|başarıyla|hata oluştu" || true

if [[ "$ready" -ne 1 ]]; then
  echo "HATA: seed bitmedi. API'yi yeniden başlatma; log: docker logs estok-api --tail 80"
  exit 1
fi

echo "==> Bayrağı kapat (yeniden başlayınca veriyi silmesin)"
FORCE_DEMO_SEED=false FORCE_DEMO_RESEED=false \
  "${COMPOSE[@]}" up -d --force-recreate --no-deps api

echo "Personel şifresi (hepsi): DemoUser123!"
echo "Admin: sunucu .env ADMIN_PASSWORD"
echo "DONE"
