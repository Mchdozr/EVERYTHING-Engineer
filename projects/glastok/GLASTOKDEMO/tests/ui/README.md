# GlaStok — Blazor UI uçtan uca testleri (Playwright)

Bu klasör, GlaStok Blazor Server arayüzü için Playwright (`@playwright/test` 1.56.1) testlerini içerir.
Testler **veri oluşturur** (`UI-E2E-` önekli ürün/müşteri, `ui-e2e-*` kullanıcılar, bu müşteriye ait
sipariş/fatura) ve kapasite testinde **çok sayıda eşzamanlı Blazor oturumu** açar.

> **Uyarı:** Yalnızca izole bir test stack'ine (yerel Docker) karşı çalıştırın. Canlı demo /
> production (`*.glastok.com`) hedefleri kod seviyesinde reddedilir.

## Kapsam

| Dosya | İçerik |
|-------|--------|
| `specs/01-login.spec.js` | Anonim kullanıcının korumalı rotalardan `/login?returnUrl=…` yönlendirmesi, login sayfasında hata çubuğu, boş form doğrulaması, hatalı şifre mesajı, doğru giriş (dashboard + returnUrl), çıkış ve çıkış sonrası refresh token durumu |
| `specs/02-page-smoke.spec.js` | `Components/Pages/**/*.razor` içindeki tüm `@page` rotalarının (admin ile) ziyareti: yükleme süreleri, konsol hataları, 4xx/5xx, Blazor hata çubuğu, hata toast'ları, "yetkiniz yok" flaşı; kenar çubuğu bağlantıları; bilinmeyen rota |
| `specs/03-workflows.spec.js` | Ürün oluşturma (+ doğrulama, arama), stok girişi, Hızlı Satış (arama + barkod/Enter, stok düşüşü, stok üstü satış), sipariş → onay → fatura → fatura kes → PDF, Excel ürün içe aktarma |
| `specs/04-roles.spec.js` | API ile Sales / Warehouse kullanıcıları (UserPermissionsTemplates şablonları) oluşturup UI'dan giriş; kenar çubuğu, butonlar, admin URL'lerine doğrudan erişim, API yetki kontrolleri |
| `specs/05-mobile.spec.js` | 375x812 mobil görünüm: login, dashboard, ürün listesi, hızlı satış, hamburger menü (yatay kaydırma, taşan/örtülen elemanlar, tablolar) |
| `specs/06-session.spec.js` | Boşta bekleme + yenileme, sekme çoğaltma (sessionStorage kopyası), yeni sekme, `window.open`, tek sekmede çıkış |
| `specs/07-capacity.spec.js` | N paralel oturum (varsayılan 5, 15, 30): dashboard → ürünler → stok raporu adım süreleri, kopma/hatalar, `docker stats` ile Blazor bellek ölçümü |
| `specs/08-a11y.spec.js` | Login, ürünler, hızlı satış, ürün formu: etiketsiz kontroller, alt'sız görseller, adsız buton/combobox |

## Gereksinimler

- Node.js 18+ ve npm
- Chromium: `@playwright/test@1.56.1` → `chromium-1194` build'i. Tarayıcılar önceden kuruluysa
  `PLAYWRIGHT_BROWSERS_PATH` ile gösterin ve indirmeyi kapatın (`PLAYWRIGHT_SKIP_BROWSER_DOWNLOAD=1`).
  Kurulu değilse: `npx playwright install chromium`.
  npm sürümü ile kurulu tarayıcı build'i uyuşmazsa `E2E_CHROMIUM_PATH=/opt/pw-browsers/chromium` gibi
  doğrudan çalıştırılabilir dosya verilebilir.
- Kapasite testindeki bellek ölçümü için `docker` CLI (yoksa ölçüm atlanır, test çalışır).

```bash
cd GLASTOKDEMO/tests/ui
PLAYWRIGHT_SKIP_BROWSER_DOWNLOAD=1 npm ci   # node_modules repoya eklenmez (.gitignore)
```

## İzole test stack'i

Örnek: API + Blazor + SQL Server yerel Docker'da (API `ASPNETCORE_ENVIRONMENT=Performance` ile —
rate limit'ler kapalı olduğu için login/arama testleri kilitlenmez). UI `http://localhost:5112`,
API `http://localhost:5015`. Demo tohum verisi (ürünler, depolar, müşteriler, siparişler) yüklü olmalıdır.

## Ortam değişkenleri

| Değişken | Varsayılan | Açıklama |
|----------|-----------|----------|
| `E2E_UI_BASE_URL` | `http://localhost:5112` | Blazor UI adresi |
| `E2E_API_BASE_URL` (yoksa `E2E_BASE_URL`) | `http://localhost:5015` | API adresi (test kullanıcıları, gerçek kayıt ID'leri, stok doğrulaması) |
| `E2E_ADMIN_USERNAME` | `admin` | Admin kullanıcı adı |
| `E2E_ADMIN_PASSWORD` | — (**zorunlu**) | Test stack'inin `ADMIN_PASSWORD` değeri. Komut satırına/loglara yazmayın |
| `E2E_ALLOWED_HOSTS` | (boş) | `localhost`/`127.0.0.1`/`::1` dışında izin verilecek host'lar (virgülle). `glastok.com`, `ledajans.com` ve production IP'leri her durumda reddedilir |
| `E2E_USER_PASSWORD` | `UiE2e!Pass-2026` | Testin oluşturduğu Sales/Warehouse/login kullanıcılarının şifresi |
| `E2E_ARTIFACTS_DIR` | `./artifacts` | Ekran görüntüleri, JSON sonuçlar, indirmeler, HTML rapor (repo dışı bir dizin önerilir) |
| `E2E_IDLE_SECONDS` | `150` | Oturum testinde sekmenin boşta bekleme süresi |
| `E2E_CAPACITY_LEVELS` | `5,15,30` | Kapasite testindeki paralel oturum sayıları |
| `E2E_CAPACITY_MAX_ERROR_RATE` | `0.2` | Bu oranı aşan turdan sonra N artırılmaz |
| `E2E_BLAZOR_CONTAINER` / `E2E_API_CONTAINER` | `gt-blazor` / `gt-api` | `docker stats` için konteyner adları (boş = ölçüm yok) |
| `E2E_PAGE_READY_TIMEOUT_MS` | `20000` | Sayfa "hazır" bekleme üst sınırı |
| `E2E_BLAZOR_PAGES_DIR` | `../../EstokDemo.Blazor/Components/Pages` | `@page` keşfi için kaynak dizin |
| `E2E_IMPORT_UNMODIFIED_TEMPLATE` | — | `1` ise Excel şablonu **değiştirilmeden** yüklenir (örnek `ORN-001` ürünü oluşur). Varsayılan: örnek satır `UI-E2E-` değerleriyle değiştirilir |
| `E2E_TRACE` | — | `1` ise hata durumunda trace saklanır. **Trace form değerlerini (şifre dahil) içerebilir**; paylaşmayın |
| `E2E_CHROMIUM_PATH` | — | Chromium çalıştırılabilir dosyası (opsiyonel) |
| `E2E_RUN_ID` | otomatik | Veri adlarındaki çalıştırma kimliği (normalde global setup üretir) |

## Çalıştırma

```bash
export E2E_ADMIN_PASSWORD='...'            # değeri loglamayın
export E2E_ARTIFACTS_DIR=/tmp/glastok-ui-artifacts
npm test                                   # tüm testler (seri, 1 worker)
npm run test:smoke                         # tek dosya
npx playwright test specs/03-workflows.spec.js -g "hızlı satış"
E2E_CAPACITY_LEVELS=5,10 npm run test:capacity
```

Güvenlik kilidi hem `playwright.config.js` yüklenirken hem de global setup'ta çalışır; hedef host
izinli değilse veya `E2E_ADMIN_PASSWORD` boşsa test başlamaz.

## Çıktılar

- `artifacts/results/*.json` — ölçümler ve gözlemler (ör. `page-smoke.json`, `workflows.json`,
  `roles.json`, `mobile.json`, `session.json`, `capacity.json`, `a11y.json`)
- `artifacts/screens/` — ekran görüntüleri; `artifacts/downloads/` — indirilen PDF/Excel
- `artifacts/results.json` (JSON reporter), `artifacts/html-report/` (`npm run report`)

## Notlar

- Uygulama oturumu yalnızca `sessionStorage`'da tutar (Playwright `storageState` bunu taşımaz).
  Giriş akışı testleri gerçek UI login'i kullanır; diğer testler hız için API'den alınan token'ı
  context'e `addInitScript` ile enjekte eder (`lib/blazor.js → injectSession`).
- Hatalı şifre denemeleri admin ile **yapılmaz** (API kullanıcı adı başına kilitler); tek kullanımlık
  `ui-e2e-login-*` kullanıcısı kullanılır.
- İndirmeler (PDF/Excel) tarayıcıda File System Access API (`showSaveFilePicker`) ile yapılır; headless
  Chromium'da diyalog açılamadığından testler ayrıca API'yi kaldırıp blob indirme yolunu doğrular.
- Sayfa "hazır" ölçütü: ana içerikte `h1` görünür ve iskelet/spinner kalmamış (`lib/blazor.js`).
  Uygulama `prerender: false` ile çalıştığından veri çağrıları sunucu tarafındadır; tarayıcı "network
  idle" süresi ayrıca kaydedilir ama içerik hazır olma süresinin yerine geçmez.
- Testler oluşturdukları veriyi silmez; tümü `UI-E2E` / `ui-e2e-` önekiyle bulunabilir.
