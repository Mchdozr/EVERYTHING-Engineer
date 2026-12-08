#!/bin/bash
set -e

echo "========================================="
echo "  GlaStok Server Setup"
echo "========================================="

# 1. Docker kurulumu
echo "[1/5] Docker kuruluyor..."
if ! command -v docker &> /dev/null; then
    curl -fsSL https://get.docker.com | sh
    systemctl enable docker
    systemctl start docker
    echo "Docker kuruldu."
else
    echo "Docker zaten kurulu."
fi

# 2. Projeyi çek
echo "[2/5] Proje indiriliyor..."
cd /opt
if [ -d "GlastokDemo" ]; then
    cd GlastokDemo
    git pull origin main
    echo "Proje guncellendi."
else
    git clone https://github.com/Mchdozr/GlastokDemo.git
    cd GlastokDemo
fi
cd GLASTOKDEMO

# 3. Environment ayarları
# GÜV-11: repoda sabit şifre tutulmaz. İlk kurulumda rastgele sırlar üretilir; mevcut .env'e dokunulmaz.
echo "[3/5] Environment ayarlaniyor..."
if [ -f .env ]; then
    echo ".env mevcut, dokunulmadi."
else
    gen() { LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c "$1"; }
    umask 077
    # Önekler SQL Server ve uygulama şifre karmaşıklığını garanti eder (büyük/küçük harf, rakam, özel karakter).
    cat > .env << ENVEOF
SA_PASSWORD=Sa1!$(gen 24)
JWT_SECRET_KEY=$(gen 64)
ADMIN_PASSWORD=Ad1!$(gen 20)
ASPNETCORE_ENVIRONMENT=Production
ENVEOF
    echo ".env olusturuldu (rastgele sirlar). Ilk admin sifresi: grep ^ADMIN_PASSWORD= .env"
fi

# 4. Backup klasörü ve izinler
echo "[4/5] Klasorler ve izinler ayarlaniyor..."
mkdir -p backups
chown 10001:0 backups   # SQL Server konteyneri (uid 10001) yedek yazabilsin (OPS-03)
chmod +x scripts/*.sh

# 5. Deploy
echo "[5/5] Container'lar baslatiliyor (bu 5-10 dk surebilir)..."
ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml up -d --build

echo ""
echo "========================================="
echo "  Kurulum tamamlandi!"
echo "========================================="
echo ""
docker compose -f docker-compose.prod.yml ps
echo ""
echo "Simdiki adim: DNS kayitlarini ekle"
echo "  glastok.com     -> 209.38.217.107"
echo "  www.glastok.com -> 209.38.217.107"
echo "  api.glastok.com -> 209.38.217.107"
