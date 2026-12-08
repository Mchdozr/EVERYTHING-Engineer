# GlaStok Production Deploy Rehberi

## 1. Sunucu Gereksinimleri

- **OS:** Ubuntu 22.04+ veya Debian 12+
- **RAM:** Minimum 2GB (önerilen 4GB)
- **Disk:** Minimum 20GB SSD
- **Port:** 80, 443 açık

## 2. Sunucu Kurulumu

SSH ile sunucuya bağlan:

```bash
ssh root@SUNUCU_IP
```

Docker ve Docker Compose kur:

```bash
curl -fsSL https://get.docker.com | sh
systemctl enable docker
systemctl start docker
```

## 3. Projeyi Sunucuya Çek

```bash
cd /opt
git clone https://github.com/Mchdozr/GlastokDemo.git
cd GlastokDemo/GLASTOKDEMO
```

## 4. Environment Ayarları

```bash
cp .env.example .env
nano .env
```

**Tüm `CHANGE_ME_` / `YOUR_` placeholder değerlerini değiştir!** Özellikle:

- `SA_PASSWORD`, `JWT_SECRET_KEY`, `ADMIN_PASSWORD`
  - `ADMIN_PASSWORD` yalnızca ilk açılışta admin şifresi olur (migration'daki seed admin'in bilinen şifresini değiştirir; verilmezse API açılmaz). Sonraki açılışlarda mevcut şifreye dokunulmaz. Unutulan admin şifresi için `.env`'e tek seferlik `ADMIN_PASSWORD_RESET=true` ekleyip API'yi yeniden başlatın, sonra satırı silin.
- **`TELEGRAM_BOT_TOKEN`** — [@BotFather](https://t.me/BotFather) → bot → API token (tırnak yok, tek satır)

Örnek:
```env
TELEGRAM_BOT_TOKEN=7123456789:AAHxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx
```

Token güncelledikten sonra API’yi yeniden başlatın:
```bash
cd /opt/GlastokDemo/GLASTOKDEMO
docker compose -f docker-compose.prod.yml up -d --build api
docker logs estok-api --tail 30
```
Logda `Telegram token dogrulandi` veya `Telegram bot servisi aktif` görmelisiniz.

## 5. Backup Klasörü

SQL Server konteyneri uid 10001 ile çalışır; klasör ona ait olmalı (aksi halde hata 3201).

```bash
mkdir -p backups
chown 10001:0 backups
chmod +x scripts/*.sh
```

## 6. İlk Deploy

```bash
# İlk seferinde auto-migration aktif olarak başlat
ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml up -d --build

# Logları izle
docker compose -f docker-compose.prod.yml logs -f

# Tüm container'lar healthy olunca Ctrl+C ile çık
```

## 7. DNS Ayarları

### demo.glastok.com (Plesk / sunucucozumleri)

Domain kaydı **dnsenable.com**’da kalır (Plesk’e transfer yok). Panel: [dnsenable](https://www.dnsenable.com/)

Hedef sunucu IP: `<PROD_SERVER_IP>`

| Tip | Host | Değer | TTL |
| --- | ---- | ----- | --- |
| A | `demo` | `<PROD_SERVER_IP>` | 300 |
| A | `api.demo` | `<PROD_SERVER_IP>` | 300 |

Deploy yolu: `docker compose -f docker-compose.prod.yml -f docker-compose.plesk.yml` (+ `scripts/deploy-plesk.sh`).  
Plesk reverse proxy: `vhost.conf` / `vhost_ssl.conf` → `127.0.0.1:8081` (UI), `127.0.0.1:8080` (API).

### glastok.com (opsiyonel / ayrı)

| Tip | Host  | Değer     | TTL  |
| --- | ----- | --------- | ---- |
| A   | `@`   | SUNUCU_IP | Auto |
| A   | `www` | SUNUCU_IP | Auto |
| A   | `api` | SUNUCU_IP | Auto |

> DNS propagation 5 dakika - 48 saat sürebilir.

## 8. SSL Kontrolü (Plesk)

DNS A kayıtları `<PROD_SERVER_IP>` olduktan sonra Let’s Encrypt:

```bash
bash /opt/GlastokDemo/GLASTOKDEMO/scripts/plesk-letsencrypt.sh
# veya:
# plesk bin extension --exec letsencrypt cli.php -d demo.glastok.com -m admin@ledajans.com
# plesk bin extension --exec letsencrypt cli.php -d api.demo.glastok.com -m admin@ledajans.com

curl -I https://demo.glastok.com
curl -I https://api.demo.glastok.com/health
```

## 9. Sonraki Deploy'lar

### Otomatik (GitHub Actions — önerilen)

`main` branch'e push → [.NET CI](../../.github/workflows/dotnet-ci.yml) build+test → başarılıysa [Deploy Production](../../.github/workflows/deploy-production.yml) sunucuda `scripts/deploy-prod.sh` çalıştırır.

**Tek seferlik GitHub Secrets** (repo → Settings → Secrets and variables → Actions):

| Secret | Örnek |
|--------|--------|
| `PROD_SSH_HOST` | `<PROD_SERVER_IP>` |
| `PROD_SSH_USER` | `root` |
| `PROD_SSH_PRIVATE_KEY` | Deploy için üretilen SSH private key (PEM, tam metin) |
| `PROD_SSH_PORT` | `22` (opsiyonel) |
| `PROD_DEPLOY_PATH` | `/opt/GlastokDemo/GLASTOKDEMO` (opsiyonel) |

Sunucuda deploy anahtarı (GitHub Actions'tan gelen public key):

```bash
# Kendi makinenizde (bir kez)
ssh-keygen -t ed25519 -C "github-actions-glastok" -f glastok-deploy -N ""

# Public key'i sunucuya ekleyin
ssh-copy-id -i glastok-deploy.pub root@SUNUCU_IP

# Private key içeriğini PROD_SSH_PRIVATE_KEY secret olarak yapıştırın
```

### Manuel

```bash
cd /opt/GlastokDemo/GLASTOKDEMO
bash scripts/deploy-prod.sh

# Auto-migration gerekiyorsa
ENABLE_AUTO_MIGRATION=true docker compose -f docker-compose.prod.yml up -d --build
```

## 10. Bakım Komutları

```bash
# Backup al (BACKUP WITH CHECKSUM + RESTORE VERIFYONLY; hata olursa çıkış kodu 1, eski yedekler silinmez)
./scripts/backup.sh

# Geri yükleme tatbikatı (canlıya dokunmaz: EstokDemo_DR'ye yükler, kayıt sayılarını karşılaştırır, siler)
./scripts/restore.sh backups/estokdemo_YYYYMMDD_HHMMSS.bak

# Canlı veritabanını yedekten geri yükle (API durdurulur ve yeniden başlatılır)
CONFIRM_RESTORE=EstokDemo ./scripts/restore.sh backups/estokdemo_YYYYMMDD_HHMMSS.bak --target EstokDemo

# Migration uygula: doğrulanmış yedek → MIGRATE_ONLY modunda tek seferlik API konteyneri (sa) → doğrulama
./scripts/migrate.sh

# Logları gör
docker compose -f docker-compose.prod.yml logs -f api
docker compose -f docker-compose.prod.yml logs -f blazor

# Container durumları
docker compose -f docker-compose.prod.yml ps

# Restart
docker compose -f docker-compose.prod.yml restart

# Tamamen durdur
docker compose -f docker-compose.prod.yml down

# En az yetkili uygulama kullanıcısı (GÜV-12, ilk deploy sonrası, önerilir)
export SQLCMDPASSWORD='<SA şifresi>'
docker exec -i -e SQLCMDPASSWORD estok-sqlserver /opt/mssql-tools18/bin/sqlcmd \
  -S localhost -U sa -C -b -v APP_DB_PASSWORD="<güçlü uygulama şifresi>" < scripts/init-db-user.sql
# .env: APP_DB_USER=estok_app, APP_DB_PASSWORD=<aynı şifre>, ENABLE_AUTO_MIGRATION=false
# Bundan sonra her deploy'da önce ./scripts/migrate.sh, sonra docker compose up -d
```

## 11. Cron ile Otomatik Backup

```bash
crontab -e
```

Her gün saat 03:00'te backup:

```
0 3 * * * cd /opt/GlastokDemo/GLASTOKDEMO && ./scripts/backup.sh >> /var/log/estok-backup.log 2>&1
```

İsteğe bağlı ortam değişkenleri (cron satırının başına yazılabilir):

- `BACKUP_KEEP=14` — yerelde tutulacak doğrulanmış yedek sayısı.
- `BACKUP_RCLONE_REMOTE=uzak:glastok-yedek` — doğrulanan yedek `rclone` ile sunucu dışına kopyalanır (rclone kurulumu ve şifreli remote ayrıca yapılmalı).
- `BACKUP_ALERT_TELEGRAM_CHAT_ID=...` — yedek başarısız olursa `.env`'deki `TELEGRAM_BOT_TOKEN` ile uyarı gönderilir.

Ayda bir `./scripts/restore.sh` ile geri yükleme tatbikatı yapın.

### Sağlık / disk / yedek uyarısı (5 dakikada bir)

```
*/5 * * * * cd /opt/GlastokDemo/GLASTOKDEMO && ./scripts/health-alert.sh >> /var/log/estok-health.log 2>&1
```

Konteyner durumu, API/Blazor `/health`, disk doluluğu (`HEALTH_DISK_MAX_PERCENT`, varsayılan %85) ve en yeni yedeğin yaşı (`HEALTH_BACKUP_MAX_HOURS`, varsayılan 26) kontrol edilir. `.env`'e `OPS_ALERT_TELEGRAM_CHAT_ID` yazılırsa sorun başladığında ve düzeldiğinde Telegram mesajı gelir (aynı sorun için tekrar tekrar mesaj gönderilmez). Konteyner logları compose'ta 5 × 20 MB ile sınırlıdır.

## 12. Metrikler ve alarmlar

`ENABLE_METRICS=true` olmadan `/metrics` açılmaz (public scrape yok). Staging scrape için reverse proxy'de `/metrics` dışarı kapatın.

İzle: istek süresi p95, `estok.http.429` / `estok.http.5xx`, `estok.telegram.outbox.pending`, Blazor `estok.http.circuit_breaks`, GC heap. Detay: `tests/performance/README.md`.



## 13. Yeni müşteri kurulumu (aynı sunucuda birden fazla firma)

Her müşteri ayrı compose projesidir (`glastok-<müşteri>`): veritabanı volume'ü, ağ ve konteyner adları
(`<müşteri>-api` vb.) müşteriye özeldir; bir müşteri diğerinin verisine bağlanamaz. Demo kurulumu
(`estok-*`) bundan etkilenmez.

```bash
cd /opt/GlastokDemo/GLASTOKDEMO
bash scripts/provision-customer.sh firma --ui-domain stok.firma.com --api-domain api.stok.firma.com \
     --ui-port 8181 --api-port 8180 [--telegram-chat-id <id>]
bash customers/firma/glastok.sh install
```

- `customers/firma/.env` (600): rastgele SA, JWT, admin ve uygulama veritabanı şifreleri; şifreler ekrana
  yazılmaz. Admin şifresi `ADMIN_PASSWORD` satırındadır. Klasör git'e ve Docker imajına girmez.
- `customers/firma/api.env` (600): API konteynerine geçen tek dosya (Telegram token, lisans anahtarları).
  SA şifresi burada yoktur; API en az yetkili `estok_app` kullanıcısıyla bağlanır.
- `install`: imajlar → SQL Server → migration → `estok_app` kullanıcısı → uygulama.
- Reverse proxy (Plesk/nginx): `stok.firma.com` → `127.0.0.1:8181` (WebSocket açık),
  `api.stok.firma.com` → `127.0.0.1:8180`; SSL Plesk'ten.
- Günlük işler: `customers/firma/glastok.sh compose ps|logs api|up -d`, `migrate` (güncellemede),
  `backup`, `restore <dosya>`, `health`. Yedekler `customers/firma/backups/` altında.
- Cron: `*/5 * * * * bash /opt/GlastokDemo/GLASTOKDEMO/customers/firma/glastok.sh health` ve günlük
  `bash .../customers/firma/glastok.sh backup`.
- Port ve alan adı çakışmaları, var olan konteyner/volume ve kullanımda olan portlar script tarafından
  reddedilir. Her müşteri SQL Server için ~2 GB RAM ayırır (`SQL_MEM_LIMIT`, `SQL_MEMORY_LIMIT_MB`).

## 14. Arayüz oturumu (GÜV-13)

Token'lar tarayıcıda tutulmaz; Blazor sunucusundaki oturumda durur, tarayıcı yalnızca şifreli bir
HttpOnly çerez (`glastok.session`) taşır.

- **HTTPS şart:** Production'da çerez `Secure` işaretlidir; düz HTTP ile açılan arayüzde giriş
  tamamlanmaz. Yalnızca HTTPS'siz iç ağ kurulumunda `Bff__SecureCookie=false` verilebilir.
- **Volume'ler:** `blazor_sessions` (oturumlar, şifreli) ve `blazor_dp_keys` (şifreleme anahtarları)
  deploy'lar arasında korunur; böylece yeni sürümde kullanıcılar çıkış yapmaz. `blazor_dp_keys`
  silinirse/değişirse tüm oturumlar düşer (herkes yeniden giriş yapar), veri kaybı olmaz.
- **Süre:** 8 saat hareketsiz oturum düşer (`Bff__IdleTimeout`, ör. `08:00:00`); "Beni hatırla"
  seçilirse çerez tarayıcı kapanınca silinmez.
- **Çıkış:** API'deki refresh token iptal edilir; aynı tarayıcıdaki diğer sekmeler de girişe döner.
- Tek Blazor kopyası varsayılır (oturumlar o konteynerin belleğinde + volume'de); birden fazla kopya
  çalıştırılacaksa oturum deposu paylaşımlı hale getirilmeli.
