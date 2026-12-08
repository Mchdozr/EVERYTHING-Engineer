# Uçtan Uca (E2E) API Testleri

Bu klasördeki testler çalışan bir API'ye **dışarıdan** (black-box) HTTP istekleri göndererek iş akışlarını,
eşzamanlılık davranışını, yetkilendirmeyi ve içe aktarma özelliğini doğrular. Bağımlılık yoktur:
Node.js 22+ (`fetch`, `node:test`, `zlib.crc32`) yeterlidir.

> **Uyarı:** Testler veri oluşturur, aynı kayda onlarca eşzamanlı istek gönderir, kullanıcı oluşturup pasifleştirir
> ve login kilitlemesini tetikler. **Yalnızca izole test ortamında** çalıştırın. Hedef `localhost/127.0.0.1`
> değilse testler başlamadan durur (`E2E_ALLOWED_HOSTS` ile açıkça izin verilmedikçe); `glastok.com` alan adları
> her durumda reddedilir.

## Ortam

Önerilen kurulum: Docker'da SQL Server 2022 Express + API + Blazor (üretimdeki bellek limitleriyle).
API'yi `ASPNETCORE_ENVIRONMENT=Performance` ile çalıştırın: bu ortamda global/rapor/arama rate limit'leri kapalıdır,
böylece eşzamanlılık testleri limitlere takılmaz. Rate limit davranışını ölçmek için `Production` kullanın
(`E2E_PRODUCTION_LIMITS=1`).

Test stack'i için gereken API ortam değişkenleri (özet):

```
ASPNETCORE_ENVIRONMENT=Performance
ENABLE_AUTO_MIGRATION=true
FORCE_DEMO_SEED=true
ConnectionStrings__DefaultConnection=Server=...;Database=EstokDemo;...
JWT_SECRET_KEY=<en az 32 bayt>
ADMIN_PASSWORD=<karmaşık şifre>
Cors__AllowedOrigins__0=https://ui.e2e-test.invalid   # Development dışında localhost origin'leri silinir; en az bir origin gerekir
Telegram__EnablePolling=false
```

## Çalıştırma

```bash
cd GLASTOKDEMO/tests/e2e
export E2E_ADMIN_PASSWORD='<test stack ADMIN_PASSWORD>'
export E2E_RESULTS_DIR=./results          # isteğe bağlı: ölçümler results/e2e-evidence.jsonl dosyasına yazılır
node --test --test-concurrency=1 --test-reporter=spec
# tek dosya:
node --test --test-concurrency=1 03-concurrency.test.mjs
```

| Değişken | Varsayılan | Açıklama |
|---|---|---|
| `E2E_BASE_URL` | `http://localhost:5015` | API adresi |
| `E2E_UI_BASE_URL` | `http://localhost:5112` | Blazor adresi (yalnızca başlık testleri) |
| `E2E_ADMIN_USERNAME` / `E2E_ADMIN_PASSWORD` | `admin` / — | Admin hesabı (şifre zorunlu) |
| `E2E_CONCURRENCY` | `20` | Eşzamanlılık testlerinde paralel istek sayısı |
| `E2E_JWT_SECRET` | — | Test stack JWT anahtarı; verilirse süresi dolmuş/yanlış audience token testleri de çalışır |
| `E2E_ROTATE_CLIENT_IP` | `1` | Login isteklerine rastgele `X-Client-IP` ekler (IP başına 20/5 dk login limiti yüzünden). GÜV-01 düzeltmesinden sonra API bu başlığa yalnızca güvenilen çağırandan uyar: test makinesinin IP'sini test stack'inde `ClientIp__TrustedProxies__0=<ip>` ile verin ya da `0` yapıp testleri daha seyrek çalıştırın. `04-security` başlık sahteleme testi güvenilmeyen IP'den koşmalıdır |
| `E2E_RESULTS_DIR` | — | Kanıt (ölçüm) dosyasının yazılacağı klasör |

## Dosyalar

| Dosya | Kapsam |
|---|---|
| `01-core-flows.test.mjs` | Kategori/depo/ürün/müşteri CRUD, doğrulamalar, stok hareketleri, hareket defteri tutarlılığı, raporlar, CSV, arama, bildirim |
| `02-sales-invoice.test.mjs` | Sipariş → onay (rezervasyon) → fatura → kes → iptal; Hızlı Satış akışı; KDV/indirim doğrulamaları; sevkiyat durumları; PDF |
| `03-concurrency.test.mjs` | Aynı kayda paralel stok çıkışı/girişi, onay/iptal/kes yarışları, numara üretimi, Hızlı Satış yarışı, transfer–rezervasyon, refresh token yarışı, karma yük sonrası değişmezler |
| `04-security.test.mjs` | Rol bazlı yetki matrisi, pasif kullanıcı/izin geri alma gecikmesi, JWT manipülasyonu, login kilitleme ve rate limit, refresh token, güvenlik başlıkları, girdi sınırları, hata sızıntısı, denetim kaydı |
| `05-product-import.test.mjs` | Excel/PDF ürün içe aktarma: biçimler, ondalık fiyat, mükerrer barkod, başlık satırları, 1000 satır sınırı, bozuk dosyalar |
| `06-scenarios.test.mjs` | Sipariş onay/iptal ve iptal/kes yarışları, yetersiz stokla paralel transfer, sayım + satış, sayımın rezerve altına inmesi, pasif ürün kodu/barkodu, iki sekmede eski formla kaydetme, yasak durum geçişleri, toplam stok senkronu, dashboard tutarlılığı, sayfa boyutu sınırları, bildirim IDOR |
| `lib/` | API istemcisi ve fikstürler (`api.mjs`), güvenlik kilidi (`config.mjs`), kanıt kaydı (`findings.mjs`), bağımlılıksız xlsx/pdf üreticisi (`files.mjs`) |

Testler **doğru davranışı** iddia eder; başarısız bir test bilinen/yeni bir hatayı gösterir. Bulguların açıklaması,
kanıtları ve önerilen düzeltmeler `GLASTOKDEMO/test-raporlari/` altındadır. Bir hata düzeltildiğinde ilgili test
kendiliğinden yeşile döner (regresyon testi olarak kalır).
