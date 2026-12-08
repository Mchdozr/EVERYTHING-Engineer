# 08 — Çok Firmalı Satış ve Ürünleşme Hazırlığı (Ledajans canlıya geçiş + diğer firmalar)

- **Tarih:** 2026-10-09
- **İncelenen kod:** `HEAD = 1585105` (branch `claude/pricing-strategy-Q3nNv`). Not: `main` = `04bb5bb`, HEAD'in 10 commit gerisinde (Excel/PDF import, ledarabul demo seeder ve PR #9 henüz `main`'de değil). CD `main`'den deploy ettiği için canlı demo bu kodu çalıştırmıyor olabilir (V).
- **Yöntem:** Kaynak kod, doküman, script ve git geçmişi incelemesi (statik). Lisans ve destek bitiş tarihleri web üzerinden teyit edildi (kaynaklar en sonda). Çalıştırılarak doğrulanan maddeler **(T)** ile işaretlidir ve ilgili test raporuna bağlanmıştır.
- **Yollar:** Aksi belirtilmedikçe `GLASTOKDEMO/` köküne göredir; `/` ile başlayanlar repo köküdür.
- **Etiketler:** **(D)** kodda/dokümanda doğrulandı · **(Ö)** öneri · **(V)** varsayım / çalışma anında doğrulanmalı · **(T)** bu çalışmadaki testlerde çalıştırılarak doğrulandı (bkz. [00-DENETIM-RAPORU.md §2](00-DENETIM-RAPORU.md#2-bulgu-tablosu)).
- **Önem:** Bu belgedeki Kritik / Yüksek / Orta / Düşük ifadeleri, ana rapordaki P0/P1/P2 karşılıklarıyla [00 §2](00-DENETIM-RAPORU.md#2-bulgu-tablosu)'de konsolide edilmiştir. **Efor:** S = küçük, yerel değişiklik · M = birden çok katman veya migration · L = kapsamlı/mimari değişiklik (gün tahmini verilmez).

---

## Özet

1. Ürün tek firma için işler durumda; ancak gerçek bir müşteriye canlı teslim ve çok firmaya satış için kritik engeller var. Çok-kiracılık (TenantId) yok; her şey "tek DB + tek stack = tek firma" varsayıyor.
2. **Kritik – Fatura PDF'i kullanılamaz:** satıcı bloğu sabit "GLASTOK DEMO / Demo Firma A.Ş. / VKN 1234567890 / Kadıköy" (`InvoicePdfService.cs:55-60`); alıcının VKN/TCKN, vergi dairesi ve adresi PDF'e hiç basılmıyor (`InvoiceMappingProfile.cs:22` Customer'ı ignore ediyor); tarih UTC basılıyor.
3. **Kritik – Canlı veritabanı:** Plesk overlay'i Azure SQL Edge 1.0.7 + `MSSQL_PID: Developer` kullanıyor (`docker-compose.plesk.yml:16,21`). SQL Edge 30.09.2025'te emekliye ayrıldı; Developer sürümü üretim lisansı değil. Ledajans verisi bu kurulumda tutulmamalı.
4. **Kritik – Yedekleme fiilen çalışmıyor:** `backup.sh` Express'te desteklenmeyen `WITH COMPRESSION` kullanıyor, `sqlcmd -b` yok, yedek klasörüne SQL yazamıyor — her durumda "Backup successful" yazıp boş klasör bırakıyor (test ortamında çalıştırılarak doğrulandı, OPS-01…03); sunucu dışı kopya ve restore prosedürü yok; repo'da veri hacmini silen script'ler (`plesk-recover.sh:12`) ve tüm iş verisini silen env anahtarı (`FORCE_DEMO_RESEED`, `docker-compose.prod.yml:55`) var.
5. **Kritik – Kimlik/sır yönetimi:** migration'lar sabit hash'li `admin` hesabı ekliyor; `ADMIN_PASSWORD` verilirse her açılışta admin şifresi sıfırlanıyor (müşteri kendi admin şifresinin sahibi olamıyor); `scripts/setup-server.sh:34-39` repo'da sabit üretim sırları yazıyor.
6. **Kapsam dışı modül:** e-Fatura menü ve butonları canlıda gizlenmeli (modül bu denetimin kapsamı dışında).
7. **Yüksek – Çok kullanıcılı kullanım:** rate limiter kimlik doğrulamadan önce çalışıyor (`Program.cs:496-498`); Blazor üzerinden gelen tüm kullanıcılar tek IP kovasını paylaşıyor (rapor 15/dk, ürün listesi+arama 30/dk, genel 240/dk – şirket geneli).
8. **Yüksek – Sürüm/teknoloji:** .NET 8 desteği 10.11.2026'da (1 ay sonra) bitiyor; paketler 8.0.0'a sabit; AutoMapper 16 lisans anahtarı olmadan kullanılıyor; CD deploy'u Plesk'te migration uygulamıyor.
9. **Yüksek – KVKK:** aydınlatma metni, saklama/imha, kişi bazlı silme/dışa aktarma yok; Telegram'a müşteri adı + teslimat adresi gidiyor (yurt dışı aktarım); denetim izi fiyat/müşteri/sipariş/fatura işlemlerini kapsamıyor.
10. **Ürün eksikleri (LED firması için en görünür):** tüm miktarlar tam sayı ve birim yok (metre/m² satılamaz), maliyet/kâr yok ("Kârlılık" raporu güncel liste fiyatı × adet), yalnız TRY, tedarikçi/satın alma ve tahsilat/cari yok, teklif/proforma yok.
11. **Çok firma:** marka ("GLASTOK Demo"), numara formatları (SIP-/FTR-), KDV seçenekleri, para birimi, domain/CORS, container adları ve compose proje adı sabit — aynı host'ta ikinci müşteri stack'i ilkinin veri hacmine bağlanabilir.
12. **Öneri:** ilk 1–10 müşteri için "müşteri başına stack + otomasyon" (effort: L); kod içi multi-tenancy (effort: L, daha büyük ve riskli) sonraya bırakılmalı.
13. **Effort:** Ledajans P0 paketi toplamda L (çoğu S/M boyutunda çok sayıda iş); çok firmalı satış hazırlığı (P1/P2) toplamda L.

---

## 1. Sabit kodlanmış firma / marka / veri

| # | Önem | Bulgu | Kanıt |
|---|---|---|---|
| 1.1 | **Kritik** | **Fatura PDF satıcı bilgisi sabit:** "GLASTOK DEMO", "Stok Yönetim Sistemi", "Demo Firma A.Ş.", "Vergi No: 1234567890", "Vergi Dairesi: Kadıköy", "İstanbul, Türkiye". `CompanyProfiles` tablosu ve ayar ekranı olduğu halde PDF bunu kullanmıyor. (D) | `EstokDemo.Infrastructure/Services/InvoicePdfService.cs:55-60`; profil: `EstokDemo.Core/Entities/CompanyProfile.cs:3-31` |
| 1.2 | **Kritik** | **Alıcı bilgileri PDF'e basılmıyor:** `InvoiceDto.Customer` mapping'de bilinçli olarak `Ignore` ediliyor; PDF uç noktası bu DTO'yu kullandığından `invoice.Customer == null` → yalnız müşteri adı basılır; VKN/TCKN, vergi dairesi, adres yok. PDF ile ilgili hiç test yok. (D) | `EstokDemo.Application/Mappings/InvoiceMappingProfile.cs:22`; `InvoicePdfService.cs:104-124` (else dalı); `EstokDemo.API/Controllers/InvoicesController.cs:86-91` |
| 1.3 | Yüksek | PDF diğer sorunlar: tarih UTC olarak basılıyor (TR 00:00–03:00 arası faturalar önceki gün görünür); "Bu fatura elektronik ortamda oluşturulmuştur" ifadesi e-Arşiv/e-Fatura olmayan belgede yanıltıcı; ₺ sabit; font "Arial" (Linux konteynerde yok → fallback; Türkçe karakter/₺ görünümü doğrulanmalı (V)). (D) | `InvoicePdfService.cs:76, 290, 160-164, 272, 36` |
| 1.4 | Yüksek | **Ürün markası UI'de sabit:** "GLASTOK" logo metni + `glastok-brand.png`; giriş sayfası `login-brand.png`, "GLASTOK. Tüm hakları saklıdır"; PWA manifest adı **"GLASTOK Demo - Stok Yönetim Sistemi"**; service worker cache adı `glastok-demo-v…`; 24 sayfanın `<PageTitle>`'ı "- Stok Yönetim Sistemi" (dil seçiminden bağımsız Türkçe). (D) | `EstokDemo.Blazor/Components/Layout/NavMenu.razor:18-23`; `EstokDemo.Shared/Services/LocalizationService.cs:133,142,157`; `EstokDemo.Blazor/wwwroot/manifest.json:2-3`; `wwwroot/service-worker.js:1,23`; `Components/App.razor:11-12`; örn. `Components/Pages/Login.razor:11` |
| 1.5 | **Kritik** | **Migration'lar her yeni DB'ye tohum ekliyor:** "Elektronik/Gıda/Giyim" kategorileri ve **sabit BCrypt hash'li `admin` (admin@estokdemo.com)**. Hash `AddBarcodeToProduct` migration'ında güncelleniyor; bu hesabın düz metin şifresi ilk commit'te (`bcfd1e9`) koddaydı. Hash–şifre eşleşmesi doğrulanmadı (V). Etkisi için bkz. 2.2. (D) | `EstokDemo.Infrastructure/Migrations/20251220180306_InitialCreate.cs:161-174`; `…_AddBarcodeToProduct.cs:42-47`; `EstokDemo.Infrastructure/Data/ApplicationDbContext.cs:59-72` |
| 1.6 | **Kritik** | **Demo verisi ve veri silme anahtarı:** `DemoDataSeeder` "Ledarabul Led Ekran Ticaret A.Ş." + VKN 1234567890, 5 personel (@glastok.com, telefonlar, ortak şifre **`DemoUser123!`**), gerçek kişi formatında 20 sahte müşteri, 480 sipariş, sahte audit IP'leri üretiyor. Development'ta veya `FORCE_DEMO_SEED/RESEED` ile çalışır. **`FORCE_DEMO_RESEED=true` admin dışındaki tüm iş verisini SQL `DELETE` ile siler** ve bu anahtar üretim compose dosyasında tanımlı; tek seferlik koruması yok — değer `.env`'de kalırsa **her API açılışında** yeniden siler (script bu yüzden bayrağı geri kapatıyor). (D) | `EstokDemo.API/Services/DemoDataSeeder.cs:19, 75-100, 102-125, 147-154, 363-387, 627, 647`; `EstokDemo.API/Program.cs:515-520`; `docker-compose.prod.yml:54-55`; `scripts/plesk-reseed-demo.sh:18-19, 44` (şifreyi ekrana basıyor) |
| 1.7 | Yüksek | **Herkese açık test dosyası:** `wwwroot/urun-test-135.pdf` (135 ürünlük test PDF'i, commit `897bf7c`) Blazor statik dosyası olarak kimlik doğrulamasız servis edilir ve her kuruluma gider. Gömülü katalog `SeedData/ledarabul-products.json` (134 ürün) her API imajına girer. (D) | `EstokDemo.Blazor/wwwroot/urun-test-135.pdf`; `EstokDemo.API/EstokDemo.API.csproj:29-31` |
| 1.8 | Yüksek | **Ledarabul'a özel scraper:** rota `api/Scraper/ledarabul/*`, izinli domain yalnız ledarabul.com, varsayılan kategori Id=1, UI metni "Ledarabul web sitesinden ürün çekin". Ledajans için faydalı olabilir; diğer firmalar için özellik bayrağı gerekir. (D) | `EstokDemo.API/Controllers/ScraperController.cs:30,71`; `EstokDemo.API/appsettings.json:17-19`; `EstokDemo.API/Services/LedarabulScraperService.cs:1116-1119`; `LocalizationService.cs:734-737` |
| 1.9 | Orta | **Telegram:** bot adı varsayılanı "GlastokBot"; `/start` cevabı "Glastok bildirim botuna hoşgeldiniz"; test mesajı "Glastok"; son kullanıcıya dönen hata metinlerinde geliştirici yolu ("GLASTOKDEMO/.env", "Visual Studio"). (D) | `appsettings.json:37`; `EstokDemo.Infrastructure/Services/TelegramService.cs:42-44`; `TelegramBotHostedService.cs:70-72`; `EstokDemo.API/Controllers/TelegramController.cs:80,89`; `LocalizationService.cs:1430`; `.env.example:14` |
| 1.10 | Yüksek | **Altyapı sabitleri:** CORS origin'leri glastok domainleri; Caddyfile glastok.com/demo/api; `deploy-plesk.sh` `demo.glastok.com` vhost yoluna yazıyor; LE script'i demo domainleri + `admin@ledajans.com`; `setup-server.sh` eski IP 209.38.217.107; container adları sabit (`estok-sqlserver/api/blazor/caddy`) ve script'ler bu adlara `docker exec` yapıyor; DB adı `EstokDemo` sabit; compose'ta üst seviye `name:` yok → proje adı klasör adından (`glastokdemo`) gelir (script'ler `glastokdemo_sqlserver_data` hacmini adıyla kullanıyor). (D) | `docker-compose.prod.yml:15,41,64-66,88,116`; `docker-compose.plesk.yml:41-44`; `Caddyfile:18-49`; `scripts/deploy-plesk.sh:11-13`; `scripts/plesk-letsencrypt.sh:4-5`; `scripts/setup-server.sh:59-61`; `scripts/backup.sh:7,17`; `scripts/plesk-recover.sh:12` |
| 1.11 | Orta | Admin kullanıcı adı `admin` ve e-postası `admin@estokdemo.com` kodda sabit. (D) | `EstokDemo.API/Services/AdminInitializationService.cs:32,83-84` |

**Öneri (Ö):** "Ürün markası" (GLASTOK — kalabilir, "Demo" kaldırılmalı) ile "müşteri kimliği" (unvan, logo, VKN, adres, IBAN — PDF/teklif/e-posta) ayrıştırılmalı; ikincisi tamamen `CompanyProfile`'dan gelmeli. Demo seeder, test PDF'i, scraper ve e-Fatura için **build/ortam bazlı özellik bayrakları**.

---

## 2. İlk kurulum / yeni firma onboarding

### 2.1 Boş veritabanıyla açılış — (D) mümkün, ama temiz değil
- Production'da demo seed çalışmaz (`Program.cs:517`); `ENABLE_AUTO_MIGRATION=true` ile şema + 3 alakasız kategori + migration-admin gelir (1.5). Depo tohumlanmaz.
- HEAD'deki PR #9 (`1585105`) boş DB'de migration çökmesini düzeltti (`…_OptimizeHighVolumeReadIndexes.cs:13-19` `IF EXISTS`); `main` hâlâ bu düzeltmeyi içermiyor (D, git log). (T) KUR-01 olarak doğrulandı.
- **[Yüksek]** CI'da gerçek SQL Server'a karşı "boş DB'den migration" veya "önceki sürümden yükseltme" testi yok; `MigrationTests` dosya içeriği kontrol ediyor, testler SQLite/InMemory (D: `EstokDemo.Tests.Unit/Infrastructure/MigrationTests.cs:14-27`; `/.github/workflows/dotnet-ci.yml:45-52`). PR #9 tipi hatalar canlıda yakalanır.

### 2.2 İlk admin — **[Kritik]** (D)
- Migration admin'i sabit hash ile ekler; `AdminInitializationService` admin varsa yalnızca `ADMIN_PASSWORD` doluysa şifreyi değiştirir (`AdminInitializationService.cs:31-58`). Compose `ADMIN_PASSWORD: ${ADMIN_PASSWORD}` değişken yoksa **boş string** geçirir (`docker-compose.prod.yml:53`) → admin şifresi git geçmişindeki eski şifre olarak kalır (V: hash eşleşmesi test edilmeli).
- `ADMIN_PASSWORD` doluysa **her API açılışında** admin şifresi bu değere geri döndürülür (`:40-48`). Müşterinin admin'i UI'dan şifresini değiştirse bile her deploy/restart'ta sıfırlanır; `.env`'i tutan taraf (tedarikçi) her zaman admin'e girebilir. Bu, sözleşmede açıkça yazılmadıkça kabul edilemez.
- "Şifremi unuttum" yalnızca "yöneticinize başvurun" (`Components/Pages/ForgotPassword.razor`; `LocalizationService.cs:163-165`); e-posta altyapısı yok (grep: SMTP/MailKit/SendGrid yok). İlk girişte şifre değiştirme zorunluluğu ve MFA yok (grep).
- **Öneri (Ö):** Boş DB'de `ADMIN_PASSWORD` yoksa fail-fast; migration'daki seed admin'i kaldıran yeni migration (veya ilk açılışta rastgele şifre + tek seferlik gösterim); sıfırlamayı yalnızca `ADMIN_PASSWORD_RESET=true` tek seferlik bayrağıyla yap; admin e-postası/kullanıcı adı env'den; `MustChangePassword` alanı. **Efor S.**

### 2.3 Firma profili — **[Yüksek]** (D)
- Ayarlar > Firma ekranında: unvan, VKN, vergi dairesi, adres, e-Fatura entegratörü, 3 harfli seri öneki (`Components/Pages/SettingsSections/SettingsCompany.razor:44-131`).
- Eksik alanlar: logo, telefon, e-posta, web, IBAN/banka, MERSİS, ticaret sicil no, KEP (`CompanyProfile.cs:5-30`). Profil PDF'te kullanılmıyor (1.1). Tek satır varsayımı (`EstokDemo.Infrastructure/Repositories/CompanyProfileRepository.cs:17-21`). Kayıtta e-Fatura entegratörü zorunlu, varsayılan "Mock" (`EstokDemo.Application/DTOs/CompanyProfileDto.cs:51-52`).

### 2.4 Belge numaralama — **[Yüksek]** (D)
- Sipariş `SIP-{yıl}-{00001}` (`EstokDemo.Infrastructure/Repositories/SalesOrderRepository.cs:129-150`), fatura `FTR-{yıl}-{00001}` (`InvoiceRepository.cs:127-148`); format/önek/sıfırlama politikası yapılandırılamaz. `CompanyProfile.InvoiceSeriesPrefix` ("GLS") yalnızca e-Fatura numarasında kullanılıyor (`EstokDemo.Application/Services/EInvoiceOrchestrator.cs:120`).
- Yıl `DateTime.UtcNow.Year` → 1 Ocak 00:00–03:00 TR arası belgeler önceki yılın serisine düşer.
- Fatura numarası **taslakta** alınıyor (`EstokDemo.Application/Services/InvoiceService.cs:86`) ve taslak fatura **hard delete** ile siliniyor, denetim kaydı yok (`InvoiceService.cs:449-459`) → numara boşlukları, iz yok.
- 99.999 sonrası string sıralama (`D5` + `OrderByDescending(string)`) bozulur [Düşük]. `StockMovementsController.cs:240-243` "SIP-" formatına regex ile bağımlı.
- Eşzamanlı oluşturmada MAX+1 çakışması: 3 deneme retry var (`InvoiceService.cs:129-145`), (T) 20 paralel istekte 8 fatura / 9 sipariş 500 ile düştü (EŞZ-01) [Orta, düşük eşzamanlılıkta nadir].

### 2.5 Varsayılan depo/kategori/veri aktarımı — **[Orta]** (D)
- Depo tohumu yok (boş DB'de önce depo açılmalı); scraper "ilk aktif depo" ve kategori Id=1 varsayıyor (`LedarabulScraperService.cs:1116-1119, 1145-1146`).
- Excel/PDF içe aktarma yalnızca ürün kartı (kod, ad, fiyat, barkod, açıklama, min stok, kategori) — **açılış stoğu, müşteri, cari bakiye aktarımı yok** (`EstokDemo.Application/Imports/ProductFileParser.cs:12-19`; `ProductFileImportService.cs:72-81`); import yalnız Admin rolü (`ProductFileImportController.cs:14`). (T) içe aktarma hataları İÇE-01…İÇE-08 olarak doğrulandı.
- Kurulum sihirbazı yok; yalnızca Ana Sayfa'da "İlk ürününüzü ekleyin" boş-durum kartı (`Components/Pages/Home.razor:70-81`).

### 2.6 KDV ve para birimi — **[Orta]** (D)
- Satır KDV seçenekleri UI'de sabit liste (`QuickSale.razor:136-140`; `SalesOrderEdit.razor:424-433`), varsayılan %20 entity/DTO'da (`SalesOrderItem.cs:12`, `InvoiceItem.cs:12`, `SalesOrderDto.cs:73`, `InvoiceDto.cs:83`); üründe KDV oranı alanı yok; sunucu 0–100 arası her oranı kabul ediyor (`CreateSalesOrderDtoValidator.cs:46-47`).
- Para birimi yalnız TRY (`EstokDemo.Core/Domain/ValueObjects/Money.cs` `CreateTurkishLira`; `LocalizationService.cs:1817-1822` ₺ sabit).

### 2.7 Operatörün bugün elle yaptığı işler (D: `DEPLOY.md:10-76`, `/AGENTS.md:64-95`, `scripts/*`)
Sunucu + Docker kurulumu → repo'yu GitHub erişimiyle klonlama → `.env` (SA/JWT/ADMIN/TELEGRAM) → compose'taki CORS/domainleri **elle düzenleme** → Plesk vhost/nginx (script demo domainine sabit) → DNS A kayıtları → Let's Encrypt (script demo domainine sabit) → `ENABLE_AUTO_MIGRATION=true` ile ilk açılış → BotFather'dan bot + her kullanıcı için chat ID'yi elle girme → cron'a backup → UI'da: firma profili, depolar, kategoriler (Gıda/Giyim'i silme), kullanıcılar/izinler, ürün import, açılış stoğu için ürün başına "Giriş" hareketi. **Tahmin: otomasyonsuz M/müşteri + veri hazırlığı.**

---

## 3. Firma bazlı konfigürasyon yüzeyi

| Ayar | Bugün nerede | Kanıt | Durum / Eksik |
|---|---|---|---|
| DB bağlantısı | env (compose'ta **`sa`** ile sabit) | `docker-compose.prod.yml:51` | App sysadmin yetkisiyle bağlanıyor; `init-db-user.sql` opsiyonel, yer tutucu şifreli |
| JWT anahtarı / süre | env `JWT_SECRET_KEY` (≥32B doğrulanıyor) + compose | `Program.cs:139-162`; `docker-compose.prod.yml:58-61` | OK. Dev compose yanlış anahtar adı kullanıyor (`ExpirationMinutes`; kod `ExpirationInMinutes` okur) `docker-compose.yml:49` [Düşük] |
| Admin şifresi | env `ADMIN_PASSWORD` (her açılışta reset) | `AdminInitializationService.cs:40-48` | Bkz. 2.2 |
| Admin kullanıcı adı/e-posta | **kod** | `AdminInitializationService.cs:83-84` | Env/kurulum sihirbazına taşınmalı |
| CORS / domain | compose env + Caddyfile + Plesk panel (repo dışı) | `docker-compose.prod.yml:64-69`; `Caddyfile` | Müşteri başına şablon gerekir |
| Telegram token/ad/polling | env (`.env`) + appsettings | `TelegramBotTokenHelper.cs:24-32`; `appsettings.json:36-39` | Token başına tek polling süreci (409) |
| Scraper domainleri | appsettings | `appsettings.json:17-19` | Ledarabul'a sabit |
| Metrik, migration, demo seed/wipe | env `ENABLE_METRICS`, `ENABLE_AUTO_MIGRATION`, `FORCE_DEMO_*` | `Telemetry/ObservabilityExtensions.cs:75-77`; `Program.cs:505,515-516` | Wipe anahtarı prod'da olmamalı |
| Firma unvanı/VKN/adres/e-Fatura | **DB** (`CompanyProfiles`, tek satır) | `CompanyProfileController.cs:49-91` | PDF kullanmıyor; logo/IBAN/iletişim yok |
| Belge numara formatı | **kod** (SIP-/FTR-, UTC yıl, 5 hane) | 2.4 | Yapılandırılamaz |
| KDV seti / varsayılan | **kod** (UI listesi, %20) | 2.6 | Ürün KDV'si ve firma KDV seti yok |
| Para birimi | **kod** (TRY/₺) | `Money.cs`; `LocalizationService.cs:1820` | Çoklu döviz yok |
| Saat dilimi | **kod** (Europe/Istanbul, bulunamazsa sessizce UTC) | `EstokDemo.Core/TurkeyTime.cs:15-28` | İş mantığı UTC; bkz. 6.8 |
| Dil | kullanıcı bazlı TR/EN/DE | `LocalizationService.cs:1785-1809` | PDF/Telegram/API mesajları yalnız TR |
| Birim (adet) | **kod**, miktarlar `int` | bkz. 7 | Birim tablosu yok |
| Menü özelleştirme | **tarayıcı localStorage** | `Components/Layout/Services/MenuService.cs:21,53` | Cihaz bazlı; firma/kullanıcı bazlı değil |
| Rate limit | **kod sabitleri** | `Options/RateLimitEnvironmentPolicy.cs:7-12` | Bkz. 6.11 |
| E-posta / SMS | **yok** | grep | Bildirim/şifre sıfırlama için gerekli |
| Yedek planı/saklama | cron + script sabiti (7 kopya, yerel) | `scripts/backup.sh:22`; `DEPLOY.md:183-193` | Bkz. 6.4 |

**Eksik firma ayarları (Ö):** numara formatı/önek/yıllık sıfırlama, KDV seti + ürün KDV'si, para birimi/kur, birimler, saat dilimi ve varsayılan dil, marka (ad/logo/renk), özellik bayrakları (e-Fatura, scraper, hızlı satış, Telegram), SMTP, PDF/teklif şablonu, mali yıl, yuvarlama kuralı.

---

## 4. Veri yaşam döngüsü ve KVKK

### 4.1 Kişisel veri envanteri (D)
| Tablo/Akış | Alanlar | Kanıt |
|---|---|---|
| Users | kullanıcı adı, e-posta (zorunlu, unique), telefon, Telegram chat ID, son giriş | `EstokDemo.Core/Entities/User.cs:160-175` |
| Customers | ad, firma, **VKN/TCKN**, vergi dairesi, telefon, e-posta, adres, il/ilçe, notlar | `Customer.cs:9-26` |
| SalesOrders | teslimat adresi, notlar | `SalesOrder.cs:37-38` |
| AuditLogs | kullanıcı adı, IP, varlık açıklaması (müşteri adı vb.), detay | `AuditLog.cs:20-72` |
| RefreshTokens | oluşturan/iptal eden IP | `RefreshToken.cs:54,59`; `Program.cs:637-638` |
| StockMovements | oluşturan kullanıcı adı, IP kolonu | `Program.cs:691-695` |
| TelegramOutbox / Notifications | mesaj metninde müşteri adı, teslimat adresi, kullanıcı adları | `NotificationService.cs:104-127, 135-146, 148-169` |
| Uygulama logları | kullanıcı adları (Information) | 4.8 |

### 4.2 Saklama / imha — **[Yüksek]** (D)
Hiçbir tablo için temizleme işi yok. `RefreshTokenRepository.DeleteExpiredAsync` tanımlı ama **hiç çağrılmıyor** (`RefreshTokenRepository.cs:90`; grep). AuditLog, Notification, TelegramOutbox repository'lerinde silme metodu yok. KVKK "kişisel veri saklama ve imha politikası" için teknik karşılık yok; ayrıca SQL Express 10 GB sınırına süresiz büyüyen tablolar katkı yapar.

### 4.3 Silme / anonimleştirme / dışa aktarma — **[Yüksek]** (D)
- Müşteri "silme" yalnızca `IsActive=false` (`CustomerRepository.cs:136-141`); kullanıcı "silme" = deaktivasyon (`UsersController.cs:376-412`). Anonimleştirme yok.
- Kişi bazlı veri dışa aktarma (KVKK md. 11 başvurusu) yok. Liste dışa aktarma yalnız ürün/kategori/depo/stok CSV (`SettingsGeneral.razor:212-281`; `ReportsController.cs:97-118`); müşteri/sipariş/fatura/hareket listesi dışa aktarılamıyor.
- `DeleteCustomer` tüm istisnaları 500'e çeviriyor (bulunamayan kayıt 404 yerine 500) (`CustomersController.cs:159-176`) [Düşük].

### 4.4 Aydınlatma / sözleşme — **[Yüksek]** (D yokluk; Ö)
UI'da aydınlatma metni, gizlilik politikası veya çerez bildirimi yok (grep: privacy/kvkk/gizlilik/çerez sonuç yok). Ledajans veri sorumlusu; yazılımı siz barındırıyorsanız **veri işleyen** olursunuz → veri işleme sözleşmesi, VERBİS kontrolü, çalışan ve müşteri aydınlatma metinleri (Ö, hukuki teyit gerekir).

### 4.5 Yurt dışına aktarım — **[Yüksek]** (D)
Telegram mesajlarında müşteri adı, teslimat adresi ve ürünler gönderiliyor (`NotificationService.cs:111-126, 140-146, 162-169`). Telegram sunucuları yurt dışında → KVKK md. 9 kapsamı (Ö: mesajları PII'siz yapın — "Yeni sipariş SIP-2026-00012, 3 kalem" — ve özelliği müşteri bazında opsiyonel kılın). Mesajlarda `*` markdown var ama `parse_mode` gönderilmiyor (`TelegramService.cs:113-116`) → yıldızlar düz metin görünür [Düşük].

### 4.6 Denetim izi kapsamı — **[Orta/Yüksek]** (D)
`IAuditLogService` yalnızca şuralarda çağrılıyor: ürün/kategori/depo **silme** (`ProductsController.cs:283`, `CategoriesController.cs:210`, `WarehousesController.cs:237`), giriş/çıkış (`AuthController.cs:87,116,193`), kullanıcı oluştur/güncelle/şifre/izin/deaktive (`UsersController.cs:161,261,323,362,409`).
**Denetlenmeyen:** ürün oluşturma/güncelleme ve **fiyat değişikliği** (`ProductPriceChangedEventHandler.cs:18-27` yalnız ILogger'a yazıyor), müşteri CRUD, sipariş oluştur/onayla/iptal, fatura oluştur/kes/iptal/taslak silme, firma profili, ürün içe aktarma (`LogImportAsync` tanımlı, hiç çağrılmıyor), Telegram ayarları. Stok hareketleri kendi tablosunda iz bırakıyor.

### 4.7 Audit IP'leri anlamsız — **[Orta]** (D kod akışı)
`AuditLogService` IP'yi `Connection.RemoteIpAddress`'ten alıyor (`AuditLogService.cs:44-54`), API'de ForwardedHeaders yok; UI çağrıları Blazor konteynerinden geldiği için kayıtlı IP pratikte hep Blazor konteynerinin iç IP'si. Blazor'un gönderdiği `X-Client-IP` yalnızca login rate limit'inde kullanılıyor (`Helpers/ClientIpResolver.cs:10-22`).

### 4.8 Loglarda PII / sır — **[Orta]** (D; token kısmı V)
- Başarılı giriş, çıkış, token yenileme, kullanıcı oluşturma ve şifre değişikliğinde kullanıcı adı Information seviyesinde loglanıyor (`AuthController.cs:115,195,291`; `UsersController.cs:163,328`; `EstokDemo.Blazor/Services/AuthService.cs:84,89`) — başarısız girişte hash'lenmesiyle tutarsız (`AuthController.cs:83-85`).
- Telegram bot token'ı URL path'inde (`TelegramService.cs:81-83,113-116`); varsayılan log seviyesi `Information` (`appsettings.json:52-56`) ve istemci `IHttpClientFactory` ile kayıtlı (`Program.cs:66`) → istek URL'si loglarına token düşmesi **muhtemel** (V: `docker logs estok-api | grep api.telegram.org`). Tracing tarafında Telegram filtrelenmiş (`Telemetry/ObservabilityExtensions.cs:25-34`) ama ILogger filtresi yok.
- Compose dosyalarında `logging:` (rotasyon) yok → json-file loglar sınırsız büyüyebilir (D; sunucu `daemon.json` bilinmiyor, V).

### 4.9 Diğer — **[Orta]** (D)
- Deaktive edilen kullanıcı veya geri alınan izin, mevcut access token süresi dolana kadar (prod 120 dk) geçerli: izinler JWT claim'inden okunuyor, istek başına `IsActive` kontrolü yok (`Security/PermissionExtensions.cs:10-30`; `docker-compose.prod.yml:60`). (T) GÜV-02/GÜV-03 olarak doğrulandı. İşten ayrılan personel için önemli.
- Kurumsal müşteri için yalnız 10 haneli VKN kabul ediliyor; TCKN ile fatura kesilen şahıs firmaları kurumsal girilemiyor (`CreateCustomerDtoValidator.cs:29-43`).

---

## 5. Üçüncü taraf lisanslar ve maliyet

| Bileşen | Sürüm (kanıt) | Lisans | Ödeme / aksiyon | Önem |
|---|---|---|---|---|
| **QuestPDF** | 2024.12.2 (`EstokDemo.Infrastructure.csproj:11`); kod `LicenseType.Community` (`InvoicePdfService.cs:17-20`) | Community: yıllık brüt gelir **< 1M USD** (halka açık şirket ve kamu hariç). v3.0 (6 Tem 2026): müşteri için geliştirilen yazılımda lisansı uygulamanın sahibi/kontrol eden/asıl faydalanan taraf belirler; 90 gün geçiş süresi. | Siz veya müşteriniz (ör. Ledajans) eşiği aşarsa Professional/Enterprise gerekir; fiyat sayfası Professional'ı ~1.999 USD+ gösteriyor (arama özeti, **teyit edilmeli**). Çok müşteriye satılan bir ürün için kimin lisanslayacağını **yazılı teyit** edin. | Yüksek |
| **AutoMapper** | 16.1.1 (`EstokDemo.Application.csproj:10`); `LicenseKey` ayarlanmamış (`Program.cs:50`) | 15+ sürümler: RPL-1.5 (karşılıklı/kopyaleft) **veya** Lucky Penny ticari lisansı; ücretsiz Community lisansı (gelir < 5M USD, diğer koşullar teyit edilmeli). Anahtarsız çalışır ama log uyarısı yazar. | Hemen: Community anahtarı al (uygunsanız) **veya** 11 map / 43 kullanımı Mapperly/elle eşlemeye taşı (**M**). RPL-1.5 kapalı kaynak dağıtımla uyumsuz. | Yüksek |
| **SQL Server (prod compose)** | `mssql/server:2022-latest` + `MSSQL_PID: Express` (`docker-compose.prod.yml:14,20`) | Express üretimde ücretsiz; sınırlar: 10 GB/DB, 1 soket/4 çekirdek, ~1.4 GB buffer pool, SQL Agent yok, **backup compression yok**. | Tag'i sabitleyin (CU). Bir müşteri 10 GB'ı veya 4 çekirdeği aşarsa Standard (çekirdek veya Server+CAL, ücretli) / Azure SQL / PostgreSQL'e geçiş değerlendirilmeli. | Orta |
| **Azure SQL Edge (Plesk canlısı)** | `azure-sql-edge:1.0.7` + `MSSQL_PID: Developer` (`docker-compose.plesk.yml:16,21`) | **30.09.2025'te emekli** (güvenlik yaması yok); Developer sürümü üretim için lisanslı değil. | Ledajans canlısı öncesi SQL Server 2022 Express'e geçiş (temiz DB). | **Kritik** |
| ClosedXML 0.104.2, HtmlAgilityPack 1.12.4, Telegram.Bot 22.9.6.2, BCrypt.Net-Next 4.0.3, Swashbuckle | csproj'lar | MIT | Ücretsiz; THIRD-PARTY-NOTICES'e ekleyin | Düşük |
| PdfPig 0.1.9, FluentValidation 11, OpenTelemetry 1.9 | csproj'lar | Apache-2.0 | Ücretsiz; Prometheus exporter **beta** (`1.9.0-beta.2`) üretimde pre-release | Düşük |
| Polly (Microsoft.Extensions.Http.Polly) | `EstokDemo.Blazor.csproj:10` | BSD-3 | Ücretsiz | Düşük |
| Test: bunit, FluentAssertions 6.12, Moq 4.20.70 | `EstokDemo.Tests.Unit.csproj` | MIT / Apache-2.0 / BSD-3 | Dağıtılmıyor. FluentAssertions 8+ ticari → körlemesine yükseltmeyin | Düşük |
| UI fontları | Space Grotesk, IBM Plex Mono (`wwwroot/fonts`) | SIL OFL 1.1 | Ücretsiz; OFL metni eklenmeli. Yalnız **latin** alt kümesi: ğ/ş/İ/₺ glifleri yok → Türkçe kelimelerde font karışır (`glasstock-design-system.css:7-16`) | Düşük |
| PDF fontu | "Arial" isteniyor (`InvoicePdfService.cs:36`) | Arial Monotype lisanslı; konteynerde yok | İmaja MS fontları kopyalamak yerine OFL bir font (ör. Noto Sans/Lato) gömüp kaydedin | Orta |
| İkonlar | SVG Razor bileşenleri; path verileri Lucide ile aynı görünüyor (ör. `Icons/PackageIcon.razor`) (V) | Lucide ISC (atıf ister) | Kaynağı belgeleyip lisans bildirimi ekleyin | Düşük |
| **.NET 8 runtime** | tüm projeler `net8.0` | MIT | **Destek 10.11.2026'da bitiyor** → .NET 10 LTS (Kas 2028'e kadar) | **Yüksek** |
| Microsoft paketleri | JwtBearer, EF Core SqlServer, HealthChecks **8.0.0**'a sabit | MIT | Geçişli bağımlılıklarda (Microsoft.Data.SqlClient 5.1.x, Microsoft.IdentityModel 7.0.x) bilinen açıklar **muhtemel** (V: `dotnet list package --vulnerable --include-transitive`). CI'da güvenlik açığı taraması yok (`dotnet-ci.yml`). | Yüksek |

---

## 6. Operasyonel profesyonellik

### 6.1 Loglama — **[Orta]** (D)
Varsayılan console logger; yapılandırılmış (JSON) çıktı, merkezi toplama, saklama politikası yok. API hata yanıtlarında korelasyon/trace ID yok (`Middleware/GlobalExceptionHandlerMiddleware.cs:49-53`); Blazor kullanıcıya bir "Ref" kodu gösteriyor ama bu kod API'ye iletilmiyor (`EstokDemo.Blazor/Services/UiErrorHelper.cs:17-18`).

### 6.2 Beklenmeyen hatalar HTTP 200 dönüyor — **[Yüksek]** (D; R)
`GlobalExceptionHandlerMiddleware`'in `default` dalı `response.StatusCode`'u hiç set etmiyor (`GlobalExceptionHandlerMiddleware.cs:126-130`; başta da set edilmiyor `:46-53`) → beklenmeyen istisnalar **HTTP 200 + gövdede `statusCode:500`** döner. İstemci başarı sanar; `estok.http.5xx` metriği bu hataları saymaz (`Telemetry/ObservabilityExtensions.cs:54-65`). (T) >1 MB gövde ve bozuk içe aktarma dosyasıyla doğrulandı (GÜV-08).

### 6.3 İzleme / alarm — **[Yüksek]** (D)
- API `/health` DB kontrolü yapıyor (`Program.cs:96-97,501`); Blazor `/health` sabit "healthy" (`EstokDemo.Blazor/Program.cs:299`); Plesk overlay'inde SQL healthcheck kapalı (`docker-compose.plesk.yml:23-24`).
- `/metrics` yalnızca `ENABLE_METRICS=true` ise ve **kimlik doğrulamasız** açılıyor (`Telemetry/ObservabilityExtensions.cs:67-77`); trace'ler toplanıyor ama exporter yok (OTLP yok) → fiilen tracing yok.
- Compose'ta Prometheus/Grafana/uptime/alarm yok; yedek başarısı, disk doluluğu, 5xx için uyarı yok. Telegram yalnız iş bildirimleri için.

### 6.4 Yedekleme ve geri yükleme — **[Kritik]** (D; bazı maddeler V)
`scripts/backup.sh`:
- `WITH COMPRESSION` (`:17`): Microsoft sürüm matrisine göre Express'te backup compression yok → `docker-compose.prod.yml`'deki Express'te BACKUP komutu hata verir. (T) Script test ortamında aynen çalıştırıldı: hata 1844 "BACKUP DATABASE WITH COMPRESSION is not supported on Express Edition" ([07](07-OPERASYON-VE-SUREKLILIK.md) OPS-02).
- `sqlcmd` `-b` olmadan çalışıyor (`:15-17`) → T-SQL hatasında bile çıkış kodu 0; `if [ $? -eq 0 ]` (`:19`) "Backup successful" yazar → **sessiz başarısızlık**. (T) Hem izin hatasında hem 1844'te "Backup successful" yazdığı, klasörün boş kaldığı görüldü (OPS-01).
- Yol `/opt/mssql-tools18/bin/sqlcmd` sabit; Azure SQL Edge imajında bu araç yok (repo'daki `plesk-try-api.sh:60-61` iki yolu deniyor; Plesk overlay'inde SQL healthcheck bu yüzden kapalı) → mevcut Plesk canlısında backup komutu çalışmaz (V; OPS-07).
- `./backups` root'un oluşturduğu bind-mount (`docker-compose.prod.yml:23`; `deploy-prod.sh:9`); SQL Server konteyneri uid 10001 ile çalışıyor → (T) hata 3201 "Operating system error 5 (Access is denied)" (OPS-03).
- [07](07-OPERASYON-VE-SUREKLILIK.md) doğru prosedürü (`WITH CHECKSUM` + `RESTORE VERIFYONLY` + farklı ada restore) yerel stack'te başarıyla denemiş (07 raporu §2) — P0-4 için başlangıç noktası.
- `.env.production`/`.env` göreli yolla okunuyor (`:9`) — cron `cd` ile çalışıyor (`DEPLOY.md:192`).
- Yalnızca **aynı sunucuda** son 7 kopya (`:22`); sunucu dışı kopya, şifreleme, bütünlük kontrolü (`RESTORE VERIFYONLY`) yok; `.env` (sırlar), Blazor DataProtection anahtarları ve e-Fatura XML hacmi yedeklenmiyor.
- Repo'da **hiçbir restore prosedürü veya script'i yok** (grep "RESTORE": sonuç yok).
- `scripts/migrate.sh` çalışmaz: runtime imajında `dotnet ef` yok (`:16-18`), fallback `docker compose run … api` sunucuyu ön planda başlatır ve Plesk overlay'ini kullanmaz (`:23-25`).
- Sonuç: **bugünkü yapılandırmayla (Express veya SQL Edge) hiç yedek alınamıyor ve bu fark edilmiyor.**

### 6.5 Yükseltme / migration prosedürü — **[Yüksek]** (D)
- CD: `main`'e her push → CI yeşilse sunucuda `git pull` + `deploy-prod.sh` (`/.github/workflows/deploy-production.yml:4-8, 42-45`). Plesk dalında `ENABLE_AUTO_MIGRATION` varsayılan **false** (`scripts/deploy-prod.sh:13-16`); shell değişkeni compose'taki `${ENABLE_AUTO_MIGRATION:-false}` (`docker-compose.prod.yml:50`) değerini ve `.env`'deki `true`'yu ezer → **CD deploy'larında migration ve `EnsureSchemaUpdates` çalışmaz** (`Program.cs:505-509`). Bekleyen migration varken API yine açılır (fail-fast kontrolü yok) → yeni kolonları kullanan uç noktalar çalışma anında patlar.
- Belgelenen Plesk deploy'u (`scripts/deploy-plesk.sh:9`) ise varsayılan `true` → iki yol tutarsız.
- İmaj **canlı sunucuda derleniyor** (`up -d --build`), imaj kayıt defteri/sürüm etiketi/geri dönüş yok; `git pull origin main || true` (`deploy-prod.sh:8`) çekme başarısızsa eski kodla devam eder; staging/onay adımı yok.
- `Program.cs:652-653` yorumu "prod'da bu idempotent CREATE tabloyu oluşturur" diyor, ancak blok yalnızca auto-migration açıkken çalışıyor (yanıltıcı yorum).

### 6.6 Kesintisiz dağıtım — **[Orta]** (D)
Konteyner yeniden oluşturma → Blazor circuit'leri bellekte olduğu için kopar, yarım formlar kaybolur; API `start_period` Plesk'te 300 sn (`docker-compose.plesk.yml:36`). Bakım bandı/duyurusu yok. (Ö) Mesai dışı bakım penceresi + UI'da "yeni sürüm" uyarısı.

### 6.7 Yıkıcı ve birbirini ezen script'ler — **[Kritik]** (D)
- `plesk-recover.sh:10-12` stack'i indirip **`docker volume rm glastokdemo_sqlserver_data`** çalıştırıyor (tüm veritabanı silinir); `/AGENTS.md:93` bunu sorun giderme için öneriyor.
- `plesk-recover.sh:14`, `plesk-fix-sql-ram.sh:19`, `plesk-start-stack.sh:5`, `plesk-try-api.sh:12` git'te takip edilen `docker-compose.plesk.yml`'i **farklı içerikle (farklı imaj: 2022 / edge:latest / edge:1.0.7, farklı bellek ve healthcheck) üzerine yazıyor** → sunucu yapılandırması git'ten sapar, bir sonraki `git pull` çakışır veya ezilir.
- (Ö) Bu script'leri `scripts/demo-only/` altına taşıyın, `PROD_GUARD` kontrolü ekleyin (ör. `if [ "$ALLOW_DESTRUCTIVE" != "yes-delete-<projeadı>" ]; then exit 1; fi`).

### 6.8 Saat dilimi — **[Orta]** (D)
`TurkeyTime` yalnız gösterimde kullanılıyor (32 kullanım, çoğu Razor). İş mantığı UTC: belge yılı `UtcNow.Year` (2.4), rapor gün kovaları UTC tarihe göre (`EstokDemo.Infrastructure/Repositories/StockMovementRepository.cs:209-222`), PDF tarihi UTC (1.3). Saat dilimi verisi bulunamazsa sessizce UTC'ye düşüyor (`TurkeyTime.cs:15-28`). (bkz. FON-10/FON-11).

### 6.9 Başlangıç yapılandırma doğrulaması — **[Orta]** (D)
Var: JWT ≥32 bayt, prod'da appsettings'te JWT anahtarı yasak, CORS boş olamaz, zorunlu bölümler (`Program.cs:139-162, 350-396, 455-462`). Yok: boş DB'de `ADMIN_PASSWORD` zorunluluğu (sadece uyarı, `AdminInitializationService.cs:61-68`), bekleyen migration kontrolü, saat dilimi, firma profili. `LocalEnvLoader` yorumunun aksine **tüm ortamlarda** `.env` arıyor (`Program.cs:26`; `Configuration/LocalEnvLoader.cs:4`).

### 6.10 Sır yönetimi — **[Kritik/Yüksek]** (D)
- **`scripts/setup-server.sh:34-39` repo'ya commit edilmiş, "Prod" isimli sabit SA/JWT/ADMIN değerlerini `.env`'e yazıyor** (değerler bu rapora kopyalanmadı). Bu script ile kurulmuş her sunucu aynı ve herkesçe bilinen sırlara sahip olur; kullanıldıysa **rotate** edin. Sır testi yalnızca `docker-compose.yml`'yi tarıyor (`EstokDemo.Tests.Unit/Security/SecretsExposureTests.cs:10-35`).
- `.env` sunucuda düz metin; değerler `docker inspect` ile görünür; uygulama `sa` ile bağlanıyor (`docker-compose.prod.yml:51`).
- CD, production'a **root** SSH ile giriyor (`/AGENTS.md:89`; `DEPLOY.md:129`) — GitHub hesabı/secret sızıntısı = sunucu root'u.
- `.dockerignore` yok; Dockerfile'lar `COPY . .` (`EstokDemo.API/Dockerfile:19`; `EstokDemo.Blazor/Dockerfile:19`) → `.env` ve `backups/` build context'e ve ara katmanlara girer (son imaja değil); büyük yedekler her build'de daemon'a gönderilir.
- `.gitignore` "launchSettings.json asla commit edilmez" dese de dosyalar takipte ve dev admin şifresi/JWT anahtarı içeriyor (`EstokDemo.API/Properties/launchSettings.json:18-22`) [Düşük, yalnız dev].

### 6.11 Rate limiter tüm şirkete tek kova — **[Yüksek]** (D kod sırası; V davranış)
`UseRateLimiter()` `UseAuthentication()`'dan **önce** (`Program.cs:496-498`) → bölümleme anahtarı `User.Identity.Name` henüz boş, `RemoteIpAddress`'e düşer (`Program.cs:222,238,251,302-306`). Blazor Server tüm API çağrılarını kendi konteynerinden yaptığı için **tüm kullanıcılar aynı kovayı paylaşır**:
- Raporlar (stok listesi dahil tüm `ReportsController`): **15/dk şirket geneli** (`ReportsController.cs:25`; `RateLimitEnvironmentPolicy.cs:7`) — Gelişmiş Raporlar sayfası tek açılışta 4 rapor çağırıyor (`AdvancedReports.razor:549,584,619,655`).
- Ürün listesi + ürün arama (typeahead): **30/dk** (`ProductsController.cs:49,109`; `RateLimitEnvironmentPolicy.cs:10`); genel 240/dk (`:12`); PDF 10/dk (`Program.cs:249-257`).
- Performans testleri `Performance` ortamında limiter'lar kapalı koşuluyor (`Program.cs:218-219,234-235`; `tests/performance/README.md:23`) → sorun testte görünmez. Davranış [04](04-PERFORMANS-VE-SINIRLAR.md)'te Production modunda ölçüldü. **Düzeltme L (toplam)** (auth'tan sonra çalıştırma + kullanıcı bazlı bölümleme).

### 6.12 Açık API vhost'u ve X-Client-IP — **[Orta/Yüksek]** (D; R)
Plesk `api.demo.glastok.com` → API'yi internete açıyor (`docker-compose.plesk.yml:5-7`); `ClientIpResolver` özel ağdan gelen `X-Client-IP`'ye güveniyor (`ClientIpResolver.cs:24-44`); yerel nginx + docker-proxy üzerinden gelen istek özel IP'den görünür → istemci IP başına giriş kilidini sahte başlıkla atlayabilir. Caddy bunu eziyor (`Caddyfile:47`) ama Plesk vhost ayarı repo'da yok. (T) başlık değiştirilerek IP kilidinin atlandığı doğrulandı (GÜV-01); kullanıcı adı başına 20/15 dk kilidi hâlâ çalışıyor. UI tarayıcıdan API'ye doğrudan gitmiyor (indirmeler Blazor üzerinden proxy'leniyor: `EstokDemo.Blazor/Program.cs:302-331`) → **public API vhost'u kapatılabilir** (Ö).


### 6.13 Kapsam dışı modül
e-Fatura modülü bu denetimin kapsamı dışındadır; canlıda menü/butonların özellik bayrağıyla gizlenmesi yeterlidir.

---

## 7. Ürün eksikleri (mevcut özellikler bağlamında) — LED ekran ticareti için önem sırası

| Sıra | Önem | Eksik | Kanıt (D) | Neden önemli (Ledajans) | Efor |
|---|---|---|---|---|---|
| 1 | Yüksek | **Ondalık miktar ve birim yok** — tüm miktarlar `int`, birim "adet" sabit | `Product.cs:30`; `StockLevel.cs:20-46`; `StockMovement.cs:45`; `SalesOrderItem.cs:10`; `InvoiceItem.cs:10`; `NotificationService.cs:76-78,111,182` | LED şerit/kablo metre, ekran m² ile satılır | L |
| 2 | Yüksek | **Maliyet/alış fiyatı ve gerçek kârlılık yok** — "Kârlılık" = satılan adet × **güncel** liste fiyatı; iskonto/fatura tutarı/maliyet yok; stok değeri satış fiyatıyla; satış trendi, en çok satanlar ve kârlılıkta manuel "Çıkış" hareketi de satış sayılıyor | `StockMovementRepository.cs:218, 276, 353-366, 392-433` (filtre `:396`); FON-11 | Yönetici yanlış kâr görür | M |
| 3 | Yüksek | **Tek para birimi (TRY)** | `Money.cs`; `Product.cs:21-28` | İthal LED ürünlerde USD/EUR liste fiyatı ve kur | L |
| 4 | Yüksek | **Fatura PDF'i ve teklif/proforma** — PDF kullanılamaz (1.1–1.3); sipariş/teklif çıktısı yok | `SalesOrdersController.cs:24-152` (PDF/çıktı ucu yok) | LED projelerinde teklif temel akış | M (PDF düzeltmesi P0'da) |
| 5 | Yüksek | **Tahsilat/ödeme ve cari hesap yok** — faturada ödeme durumu yok, vade takip edilmiyor | `Invoice.cs:18-63` | Alacak takibi | L |
| 6 | Yüksek | **Tedarikçi/satın alma yok** — mal kabul yalnız "Giriş" hareketi (tedarikçi, alış fiyatı, irsaliye yok) | `EstokDemo.Core/Entities` (Supplier/Purchase yok) | Maliyet ve stok girişi izlenebilirliği | L |
| 7 | Yüksek | **Genel arama (Ctrl+K) çalışmıyor** — `p.Code.Value`/`p.Barcode.Value` LINQ içinde değer dönüştürücülü tipte → çevrilemez | `EstokDemo.Infrastructure/Services/SearchService.cs:52-60`; (T) FON-01: ≥2 karakterde 500 | Günlük kullanım | S |
| 8 | Orta | **Sipariş düzenleme yok** (taslak dahil), fatura düzenleme yok | `SalesOrdersController.cs:24-152`; `InvoicesController.cs:30-213` (PUT {id} yok) | Hatalı sipariş = iptal + yeniden | M |
| 9 | Orta | **İade:** yalnız tam fatura iptali stok iadesi yapıyor; kısmi iade/iade faturası yok (`InvoiceType.Return` tanımlı, kullanılmıyor) | `InvoiceService.cs:350-395`; `Invoice.cs:5-9` | Arızalı modül/kart iadeleri | M |
| 10 | Orta | **Fiyat değişikliği denetimi/fiyat geçmişi yok** | 4.6 | Satış ekibi fiyat oynarsa iz yok | S |
| 11 | Orta | **Liste dışa aktarma yok** (fatura/sipariş/müşteri/hareket); muhasebeye aktarım yok | 4.3 | Muhasebeci ihtiyacı | M |
| 12 | Orta | **Sayım:** yalnız tek tek "Düzeltme" hareketi; sayım listesi/fark raporu yok | `StockMovementEdit.razor:318` (hareket tipleri) | Dönem sonu sayım | M |
| 13 | Orta | **Şifre sıfırlama self-servis ve e-posta bildirimleri yok** | 2.2 | Destek yükü | M |
| 14 | Orta | **Şahıs firması (TCKN'li kurumsal) girilemiyor** | `CreateCustomerDtoValidator.cs:29-43` | B2B müşterilerin önemli kısmı | S |
| 15 | Düşük | Oturum `sessionStorage`'da → yeni sekmede yeniden giriş gerekebilir | `wwwroot/js/auth.js:24-31` (sekmeler arası paylaşım yok) (V davranış) | Kullanıcı deneyimi | S |
| 16 | Düşük | Hızlı satış her işlemde "FATURA" üretiyor, perakende fiş yok | `QuickSale.razor:739-755` | POS kullanımı sınırlı | — |
| 17 | Düşük | Ürün görseli, çoklu teslimat adresi, seri no/garanti takibi yok | entity'ler | LED kontrol kartlarında seri no/garanti faydalı (Ö) | — |

---

## 8. Dokümantasyon ve destek hazırlığı

| Önem | Bulgu | Kanıt (D) |
|---|---|---|
| **Yüksek** | `GLASTOKDEMO/README.md` "Docker (Recommended): `docker-compose up -d`" diyor → bu **dev** compose: `ASPNETCORE_ENVIRONMENT` varsayılan Development (demo seed, Swagger, gevşek limitler) ve SQL 1433 dışa açık. Operatör bunu müşteri sunucusunda çalıştırırsa demo veri + açık SQL portu. | `README.md:25-35`; `docker-compose.yml:14-15,41`; `.env.example:19` |
| Orta | `/AGENTS.md` gerçekle uyumsuz: launchSettings'te `REPLACE_ME_LOCAL_DEV` yok (48 karakterlik başka anahtar var); "10 ürün/3 kategori/3 depo" → gerçekte 134 ürün, 5 depo, 20 müşteri, 480 sipariş, 5 personel; "5 istek/5 dk" → gerçekte prod 20/5 dk (dev 30) + IP+kullanıcı 5/15 dk ve kullanıcı 20/15 dk kilidi; `PLESK-HANDOFF.md` repo'da yok. | `/AGENTS.md:49,51,52,67`; `Program.cs:195-204`; `AuthController.cs:329-331` |
| Orta | Kök `README.md`: "Bootstrap 5" (kullanılmıyor), Blazor portu 5000 (gerçekte 5112), yer tutucu klon URL'si, LocalDB adımları, `Core/DTOs` (DTO'lar Application'da). | `/README.md:37,49,53-68,82,99` |
| Orta | `DEPLOY.md`: geri yükleme bölümü yok; cron'u bozuk backup script'ine dayanıyor; adım 6 ve 9 Plesk overlay'ini atlıyor (`-f docker-compose.plesk.yml` yok) → Plesk host'ta overlay'siz `up` SQL imajını değiştirmeye çalışır (V). | `DEPLOY.md:70,153,159-193` |
| Düşük | `tests/performance/README.md` zamanlanmış performans workflow'undan bahsediyor; `.gitignore` iki workflow'u whitelist'liyor; dosyalar yok. | `tests/performance/README.md:25-26`; `/.gitignore:33-34` |
| Orta | **Sürümleme yok:** csproj'larda `Version` yok, UI'de sürüm gösterilmiyor, git tag yok, CHANGELOG/sürüm notu yok. | grep; `git tag` boş |
| Düşük | API dokümanı: Swagger yalnız Development (`Program.cs:43-47,469-473`); dış entegrasyon için yayınlanmış API/sürümleme yok. | — |
| Orta | **Destek araçları:** Aktivite günlüğü sayfası var (`Components/Pages/Admin/ActivityLog.razor`; `UsersController.cs:415`) ama kapsamı dar (4.6); "kullanıcı gibi gör"/impersonation yok; hata referansı API'ye gitmiyor (6.1); tanılama sayfası (sürüm, DB boyutu, son yedek) yok. | — |
| Orta | **Kullanıcı kılavuzu / eğitim materyali yok.** | — |
| Düşük | **i18n:** sözlük 1.501 anahtar × TR/EN/DE eksiksiz; ancak 24 sayfa başlığı sabit Türkçe sonek, API hata mesajları yalnız Türkçe (ör. `GlobalExceptionHandlerMiddleware.cs:52`, `AuthController.cs:90`), PDF/Telegram/CSV başlıkları yalnız Türkçe (`ReportsController.cs:114-116`), `NavMenu.razor:72` sabit başlık, ~26 Almanca metinde umlaut yerine ae/oe/ue ("Loschen", "Zurueck"), latin font alt kümesi (5). | `LocalizationService.cs` |
| Düşük | Repo hijyeni: boş `GITHUB_YUKLEME.md`, Windows yolu içeren `GITHUB_PUSH_KOMUTLARI.txt`, `EstokDemo.API.http` var olmayan `/weatherforecast` ucunu çağırıyor. | `/GITHUB_YUKLEME.md`; `/GITHUB_PUSH_KOMUTLARI.txt:5`; `EstokDemo.API/EstokDemo.API.http:3` |

---

## 9. Çok firmalı strateji

### 9.1 Bugünkü durum (D)
Kodda TenantId/CompanyId yok; `CompanyProfiles` tek aktif satır; Telegram tek token; compose dosyaları ve script'ler tek stack, tek domain, sabit container adları ve sabit proje adı (`glastokdemo`) varsayıyor. **Uyarı:** repo'yu ikinci bir müşteri için başka bir dizine klonlasanız bile compose dosyası yine `GLASTOKDEMO` adlı klasörde olduğundan proje adı aynı kalır → `docker compose up` ilk müşterinin konteynerlerini yeniden oluşturur ve **aynı `sqlserver_data` hacmine bağlanır** (compose davranışı; üst seviye `name:` yok). Bugünkü Plesk sunucusunda demo ve Ledajans stack'i aynı container adları ve `127.0.0.1:8080/8081` portları nedeniyle birlikte çalışamaz (`docker-compose.prod.yml:15,41,88`; `docker-compose.plesk.yml:29-30,47-48`).

### 9.2 Seçenek (a): Müşteri başına stack + otomasyon
Gerekenler (Ö):
1. **Compose şablonu**: üst seviye `name: ${CUSTOMER_SLUG}`, `container_name` kaldırılır, port/domain/CORS/DB adı değişkenleştirilir, SQL imajı CU etiketine sabitlenir, `logging:` rotasyonu, FORCE_DEMO_* prod'dan çıkarılır — **M**.
2. **`.env` şablonu + sır üretimi** (`openssl rand`), müşteri başına least-privilege SQL login — **S**.
3. **`provision-customer.sh`**: dizin/env oluşturma, DNS kontrolü, reverse proxy (Caddy veya Plesk CLI) + TLS, ilk açılışta migration, health doğrulama, admin bootstrap, firma profilini API ile doldurma — **M**.
4. **İmaj kayıt defteri + semver**: CI'da imaj build/push (GHCR), sunucuda yalnız `pull`; `update-all.sh` (envanter → yedek → pull → migration → health → hata varsa geri dön), canary/halka dağıtım; root yerine deploy kullanıcısı — **M**.
5. **Müşteri başına yedek**: düzeltilmiş script, sunucu dışı şifreli kopya (restic/rclone), saklama, restore script'i + aylık restore testi, başarısızlık alarmı — **M**.
6. **İzleme**: uptime (ör. Uptime Kuma), disk, yedek tazeliği, 5xx → tedarikçi Telegram'ına operasyon alarmı — **M**.
7. **Envanter + runbook'lar** (`customers.yaml`: domain, sunucu, sürüm, iletişim) — **M**.

**Toplam L (toplam)** (tek seferlik). Müşteri başına marjinal kurulum L (toplam) + veri aktarımı/eğitim M.
**Kaynak:** Plesk limitlerine göre stack başına ≈ 3.3 GB RAM (SQL 2048m + API 768m + Blazor 512m; `docker-compose.plesk.yml:17,31,49`). Ara çözüm (Ö): app konteynerleri müşteri başına, **tek SQL Server instance'ında müşteri başına ayrı DB ve ayrı login** — RAM'i düşürür; Express sınırları instance başınadır (≈1.4 GB buffer pool, 4 çekirdek; 10 GB DB başına) → küçük 3–5 müşteri için yeterli olabilir (V).
**Artıları:** veri izolasyonu (KVKK, müşteri başına yedek/geri yükleme), çapraz sızıntı riski yok, müşteri bazlı özellik bayrağı (ör. Ledarabul scraper), kod değişikliği küçük. **Eksileri:** N kez güncelleme/izleme, sunucu maliyeti, sürüm sapması riski (otomasyonla yönetilir).

### 9.3 Seçenek (b): Kod içinde multi-tenancy (tek DB, satır bazlı)
Değişmesi gerekenler (D = bugünkü global varsayım):
- **Veri modeli:** 19 entity'nin (`EstokDemo.Core/Entities/`, 19 dosya) neredeyse tamamına `TenantId` + backfill migration'ı; EF global query filter'lar + `SaveChanges`'ta otomatik damgalama.
- **Global unique index'ler → (TenantId, …):** `Products.Code` ve `Barcode` (`ProductConfiguration.cs:50-54`), `Categories.Name` (`CategoryConfiguration.cs:22-23`), `Warehouses.Code` (`WarehouseConfiguration.cs:26-27`), `Users.Username/Email` (`UserConfiguration.cs:37-41`), `SalesOrders.OrderNumber` (`SalesOrderConfiguration.cs:31`), `Invoices.InvoiceNumber` (`InvoiceConfiguration.cs:25`). Kullanıcı adları global mi kiracı bazlı mı kararı (giriş ekranında firma kodu/subdomain).
- **Numara dizileri:** MAX+1 + process-geneli `static SemaphoreSlim` (`SalesOrderRepository.cs:127-150`; `InvoiceRepository.cs:125-148`) → kiracı başına sequence tablosu.
- **Önbellek ve kilit anahtarları:** `"Warehouses_Active"`, `"Categories_Active"` (`Options/CacheOptions.cs:13,18`; `WarehousesController.cs:63-81`; `CategoriesController.cs:56`), giriş kilidi anahtarları (`AuthController.cs:70-71`).
- **Filtreyi atlayan ham SQL:** dashboard sayımları `SqlQueryRaw` (`EstokDemo.Infrastructure/Services/DashboardService.cs:56-71`), demo wipe tüm kiracıları siler (`DemoDataSeeder.cs:78-96`).
- **CompanyProfile tek satır** (`CompanyProfileRepository.cs:17-21`) → kiracı başına profil + logo deposu.
- **Telegram:** process başına tek token/polling (`TelegramBotHostedService.cs:18-25`), global outbox (`TelegramOutboxWorker.cs:60-108`), rol bazlı alıcı sorgusu (`TelegramService.cs:137-153`) → paylaşılan tek bot + deep-link ile kullanıcı eşleme, kiracı filtresi.
- **Arka plan işçileri:** `TelegramOutboxWorker`, `EInvoiceOutboxWorker`, `EInvoiceStatusPoller` (`Program.cs:68-69,78-79`) → kiracı bağlamıyla çalışma.
- **Dosya depolama:** `/app/einvoice-storage` (`docker-compose.prod.yml:70-71`) → kiracı alt klasörleri.
- **JWT:** claim'lere `tenant_id` (`AuthController.cs:445-452`), her istekte doğrulama; Blazor `JwtAuthenticationStateProvider`.
- **Admin bootstrap:** tek global admin (`AdminInitializationService.cs`) → platform yönetici paneli + kiracı provizyonu/askıya alma.
- **Rate limit** bölümleri kiracı+kullanıcı (6.11), dinamik CORS/origin (`Program.cs:398-413` statik liste), subdomain → kiracı çözümleme.
- **Operasyon:** tek DB tüm müşteriler için 10 GB Express sınırını paylaşır → Standard/Azure SQL maliyeti; kiracı bazlı yedek/geri yükleme ve KVKK silme için mantıksal dışa/içe aktarma araçları; kiracılar arası sızıntı için uç nokta bazlı otomatik testler + sızma testi.

**Efor L (toplam)** (model+migration 4–6, kiracı çözümleme/filtreler/önbellek/numaralar 5–8, platform yönetimi/provizyon 5–10, Telegram 2–4, profil/marka/PDF 3–5, kiracı bazlı yedek/dışa aktarma/silme 4–6, güvenlik testleri 5–10, operasyon 2–4) + kalıcı test yükü. **Risk:** tek hata = kiracılar arası veri sızıntısı (KVKK ihlali).

### 9.4 Karşılaştırma ve öneri
| Kriter | (a) Stack başına | (b) Multi-tenancy |
|---|---|---|
| Başlangıç eforu | L | L (+ (a)'daki ortak işlerin bir kısmı) |
| Müşteri başına maliyet | Sunucu/RAM (≈3.3 GB/stack) + S kurulum | Çok düşük |
| Veri izolasyonu / KVKK | Güçlü (ayrı DB) | Mantıksal; sızıntı riski |
| Müşteri bazlı yedek/geri yükleme | Kolay (DB yedeği) | Zor (mantıksal) |
| Güncelleme | Otomasyonla N stack | Tek dağıtım |
| SQL lisansı | Express müşteri başına yeterli | Ortak DB hızla Standard'a zorlar |
| Özelleştirme (Ledarabul gibi) | Bayrakla kolay | Kiracı bazlı bayrak gerekir |

**Öneri (Ö):** İlk 1–10 müşteri için **(a)**, mümkünse "müşteri başına app + paylaşılan SQL instance'ında müşteri başına DB" varyantı. Her iki modelde de gereken işleri şimdi yapın (marka/numara/KDV/para birimi yapılandırması, kurulum sihirbazı, PDF şablonu, global sabitlerden kaçınma). (b)'yi ~10–20+ müşteri veya self-servis SaaS kaydı gündeme geldiğinde yeniden değerlendirin; o noktada SQL Server lisans tavanını kaldırmak için PostgreSQL'e geçiş de değerlendirilebilir (V: ham SQL, `rowversion`, filtreli index farkları; tahmini L).

---

## 10. Öncelikli kontrol listeleri

### 10.1 Ledajans canlıya geçiş öncesi

**P0 — canlıdan önce zorunlu**

| ID | İş | Bulgu | Efor |
|---|---|---|---|
| P0-1 | Fatura PDF'i: satıcı = `CompanyProfile` (+ logo/iletişim/IBAN/MERSİS alanları), alıcı VKN/TCKN/vergi dairesi/adres (fatura anı **snapshot**), TR saatiyle tarih, OFL font; e-Arşiv entegrasyonu yoksa belge adı "PROFORMA / SİPARİŞ ÖZETİ" + "mali değeri yoktur" ibaresi | 1.1–1.3 | M |
| P0-2 | e-Fatura menü/butonlarını özellik bayrağıyla gizle (kapsam dışı modül) | 6.13 | S |
| P0-3 | Ayrı ve temiz canlı ortam: SQL Server 2022 Express (CU etiketi sabit), **demo DB'den geçiş yok**, ayrı compose proje adı/portlar (demo ile aynı host'taysa) | 5, 9.1 | M (+sunucu) |
| P0-4 | Yedek & geri yükleme: `backup.sh` düzelt (`COMPRESSION` kaldır veya dosyayı sonradan sıkıştır, `-b`, doğru sqlcmd yolu, dizin izinleri, parametreler), sunucu dışı şifreli kopya, `.env` + DP anahtarları, restore script'i + **gerçek restore testi**, başarısızlık alarmı | 6.4 | M |
| P0-5 | Sırlar: `setup-server.sh` sabitlerini kaldır, kullanıldıysa rotate et; müşteri başına güçlü sır üretimi; uygulama için `sa` değil least-privilege login; CD için root yerine deploy kullanıcısı | 6.10 | M |
| P0-6 | Admin bootstrap: migration admin'ini etkisizleştir, boş DB'de `ADMIN_PASSWORD` yoksa fail-fast, her açılışta reset'i kaldır (tek seferlik bayrak), admin e-postası env'den, ilk girişte şifre değişimi | 2.2 | S |
| P0-7 | Demo/yıkıcı unsurlar: `FORCE_DEMO_*` prod compose'tan çıkar ve prod'da reddet; `plesk-recover.sh` vb. script'lere koruma; `urun-test-135.pdf` kaldır; Gıda/Giyim kategorilerini temizle; manifest'ten "Demo" | 1.6–1.7, 6.7 | S |
| P0-8 | Deploy/migration prosedürü: CD'de yedek → migration adımı, bekleyen migration varsa fail-fast, `git pull … || true` kaldır, `main`'e geçmeden önce staging/onay | 6.5 | M |
| P0-9 | Rate limiter'ı kimlik doğrulamadan sonra çalıştır / kullanıcı bazlı bölümle + 3–5 kullanıcıyla yük testi | 6.11 | S |
| P0-10 | `GlobalExceptionHandlerMiddleware` default dalında 500 dön; API hata yanıtlarına trace ID ekle | 6.2, 6.1 | S |
| P0-11 | Public API vhost'unu kapat veya `X-Client-IP`'yi proxy'de ez | 6.12 | S |
| P0-12 | KVKK asgari: aydınlatma metinleri (çalışan/müşteri), veri işleme sözleşmesi, Telegram mesajlarından kişisel veriyi çıkar, log'da kullanıcı adı/token filtresi (`System.Net.Http.HttpClient` → Warning), saklama süreleri + temizlik işi (refresh token, outbox, bildirim, audit) | 4.2–4.8 | M + hukuk |
| P0-13 | Lisans: AutoMapper Community anahtarı (veya Mapperly'ye geçiş M), QuestPDF kullanım biçimi için yazılı teyit | 5 | M |
| P0-14 | Güvenlik yamaları: 8.0.0 paketlerini 8.0.x son sürüme çek, CI'a `--vulnerable` kontrolü | 5 | S |
| | **P0 toplam** | | **L (toplam)** |

**P1 — canlıdan sonraki ilk 1–2 ay (Ledajans)**

| ID | İş | Bulgu | Efor |
|---|---|---|---|
| P1-1 | .NET 10 LTS'e yükseltme (8'in desteği 10.11.2026'da biter) | 5 | L |
| P1-2 | Ondalık miktar + birim (adet/metre/m²/set) | 7 #1 | L |
| P1-3 | Alış fiyatı/maliyet + fatura satırlarından gerçek kârlılık | 7 #2 | M |
| P1-4 | Döviz (USD/EUR fiyat, kur, TL'ye çevrim) | 7 #3 | L |
| P1-5 | Teklif/proforma PDF + taslak sipariş düzenleme | 7 #4, #8 | M |
| P1-6 | Tahsilat + basit cari hesap | 7 #5 | L |
| P1-7 | Tedarikçi + mal kabul (alış) | 7 #6 | L |
| P1-8 | Genel aramayı düzelt | 7 #7 | S |
| P1-9 | Denetim izi kapsamı (fiyat, müşteri, sipariş, fatura, import, firma profili) + doğru istemci IP | 4.6–4.7 | M |
| P1-10 | İzleme/alarm, log rotasyonu ve merkezi log | 6.1, 6.3 | M |
| P1-11 | Saat dilimi düzeltmeleri (rapor günleri, belge yılı) | 6.8 | M |
| P1-12 | Liste dışa aktarma (fatura/sipariş/müşteri Excel), şahıs firması TCKN desteği | 7 #11, #14 | M |
| P1-13 | Kullanıcı devre dışı bırakma/izin geri alma anında etkili olsun (istek başına kontrol veya kısa access token) | 4.9 | S |
| P1-14 | Sürüm numarası UI'de + CHANGELOG + git tag; Türkçe kullanıcı kılavuzu + yönetici runbook'u | 8 | L |
| | **P1 toplam** | | **L (toplam)** (çoğu fonksiyonel geliştirme; kapsam Ledajans ile önceliklendirilmeli) |

### 10.2 Çok firmalı satış için

| ID | Öncelik | İş | Efor |
|---|---|---|---|
| M-1 | P1 | Marka/kimlik yapılandırması: ürün adı, logo, renkler, sayfa başlığı, manifest; müşteri logosu; "Demo" ifadelerinin kaldırılması; Telegram mesaj şablonları | M |
| M-2 | P1 | Firma ayarları: numara formatı/önek/yıllık sıfırlama (TR saatine göre), KDV seti + ürün KDV'si, para birimi, saat dilimi, varsayılan dil, birimler, özellik bayrakları (e-Fatura, scraper, hızlı satış, Telegram), SMTP | L |
| M-3 | P1 | İlk çalıştırma sihirbazı (firma bilgisi, ilk depo, kategoriler, KDV, numaralandırma, admin şifresi) + müşteri ve açılış stoğu içe aktarma | L |
| M-4 | P1 | Kurulum otomasyonu: compose/env şablonu, sır üretimi, `provision-customer.sh`, DNS/TLS/proxy, health, envanter (9.2 #1–3, #7) | L |
| M-5 | P1 | İmaj kayıt defteri + semver + `update-all.sh` (yedek→pull→migrate→health→rollback), canary | M |
| M-6 | P1 | Müşteri başına yedek/geri yükleme, sunucu dışı kopya, aylık restore testi (P0-4'ün genelleştirilmesi) | M |
| M-7 | P1 | İzleme: uptime, disk, yedek tazeliği, 5xx → tedarikçi operasyon kanalı | M |
| M-8 | P2 | Telegram: müşteri başına bot veya paylaşılan bot + deep-link eşleştirme | M |
| M-9 | P2 | Destek araçları: API korelasyon ID, tanılama sayfası (sürüm, DB boyutu, son yedek), denetimli "kullanıcı gibi gör" | M |
| M-10 | P2 | CI: gerçek SQL Server'da boş DB + önceki sürümden migration testi, NuGet audit, imaj taraması | M |
| M-11 | P2 | Hukuki/ticari paket: EULA/SaaS sözleşmesi, SLA, KVKK veri işleme sözleşmesi şablonu, THIRD-PARTY-NOTICES (OFL fontlar, Lucide ISC, MIT/Apache) | M + hukuk |
| M-12 | P2 | Dokümantasyon: tek kaynak kurulum kılavuzu (README/DEPLOY/AGENTS uyumu), yönetici kılavuzu, sürüm notları, API dokümanı | M |
| M-13 | P2 | Lisans bütçesi: QuestPDF Professional (gerekirse), AutoMapper (veya kaldırma), SQL Server Standard eşiği (10 GB/4 çekirdek) | maliyet kalemi |
| | | **Toplam (P0 hariç)** | **L (toplam)** |
| (b) | P2+ | Kod içi multi-tenancy (yalnızca ~10–20+ müşteri veya SaaS kararı sonrası) | +L |

---

## 11. Test bulgularıyla ilişki

Bu belgedeki yedekleme (OPS-01…04, 07), HTTP 200 hata yanıtı (GÜV-08), genel arama (FON-01), IP kilidi atlatma (GÜV-01), token geri alma gecikmesi (GÜV-02/03), belge numarası çakışması (EŞZ-01) ve saat dilimi (FON-10/11) maddeleri hem kodda hem çalıştırılarak doğrulanmıştır. Diğer fonksiyonel, eşzamanlılık ve yetki hataları için bkz. [00-DENETIM-RAPORU.md §2](00-DENETIM-RAPORU.md#2-bulgu-tablosu); bunlar P0 sonrası hata düzeltme sprintine alınmalıdır.

---

## Kaynaklar (lisans ve destek tarihleri — web, 2026-10-09)
- QuestPDF lisans metni (Community/Professional/Enterprise v3.0, 6 Tem 2026): https://github.com/QuestPDF/QuestPDF/blob/main/LICENSE.md
- QuestPDF fiyat ve lisans rehberi: https://questpdf.com/pricing.html · https://www.questpdf.com/license/guide.html · https://www.questpdf.com/license/community.html
- AutoMapper 15+ lisansı (RPL-1.5 / ticari): https://www.nuget.org/packages/AutoMapper/15.0.1/License · https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/ · https://abp.io/docs/latest/framework/infrastructure/luckypenny-automapper
- Azure SQL Edge emeklilik (30.09.2025): https://learn.microsoft.com/en-us/azure/azure-sql-edge/features · https://www.directionsonmicrosoft.com/reports/azure-sql-edge-to-retire-in-sept-2025-limited-migration-options/
- Azure SQL Edge konteynerinde sqlcmd yolu: https://learn.microsoft.com/azure/azure-sql-edge/deploy-portal · https://github.com/microsoft/mssql-docker/issues/898
- .NET 8/9 destek sonu (10.11.2026): https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/
- SQL Server backup compression sürüm desteği: https://learn.microsoft.com/en-my/sql/database-engine/configure-windows/view-or-configure-the-backup-compression-default-server-configuration-option
