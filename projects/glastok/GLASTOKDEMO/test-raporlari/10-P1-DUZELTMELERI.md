# 10 — P1 Düzeltmeleri (kod)

**Tarih:** 9 Ekim 2026 · **Dal:** `claude/pricing-strategy-Q3nNv` (main'e dokunulmadı) · **Kapsam:** [00](00-DENETIM-RAPORU.md)'daki 38 P1 bulgudan **kod değişikliğiyle** kapatılabilenler; ayrıca P0 raporunda açık kalan fatura kopyası (FON-13) ve bu turda bulunan iki ek sorun. e-Fatura kapsam dışı. Büyük (L) işler ve sunucu/deploy işleri bu turda yapılmadı (§6, §7).

## 1. Özet

| Durum | P1 sayısı | Bulgular |
|---|---|---|
| ✅ Bu turda kodla kapatıldı | 18 | OPS-10, OPS-18 · FON-02, FON-04, FON-06, FON-11, FON-12, FON-14, FON-15 · EŞZ-04 · GÜV-09 · İÇE-03, İÇE-04 · UI-21 · PRF-03, PRF-04 · ÜRN-05, ÜRN-06 |
| ✅ P0 turunda kapatılmıştı | 10 | EŞZ-03, FON-05, GÜV-03, GÜV-05, GÜV-06, GÜV-07, GÜV-15, İÇE-05, UI-04, UI-06 |
| 🟡 Kod kısmı bitti, sunucu / karar işi kaldı | 6 | OPS-20 (izleme kurulumu) · GÜV-12 (sunucuda uygulama kullanıcısı) · GÜV-17 (hukuki kontrol, VERBİS) · GÜV-13 (CSP bitti; BFF ayrı L iş) · PRF-01 (sunucu bellek limiti) · ÜRN-03 (lisans anahtarı / teyit) |
| ⬜ Büyük iş (L) — onay bekliyor | 3 | OPS-17 (.NET 10; güvenlik yamaları bu turda yapıldı) · FON-18 (ondalık miktar + birim) · ÜRN-04 (firma ayarları ekranı) |
| ⬜ Deploy hattı işi | 1 | OPS-12 (registry, sağlık kapısı, geri dönüş) |

**P1 listesi dışında bu turda kapatılanlar:**

- **FON-13 (P0) kalan kısım.** Kesilmiş faturanın satıcı ve alıcı bilgisi kesim anında saklanıyor.
- **Şema kayması (yeni bulgu).** 5 kolon yalnızca açılış SQL'iyle ekleniyordu; temiz kurulumda ilk stok hareketi düşüyordu.
- **Bağımlılık güvenlik açıkları (OPS-17 kapsamı).** Yüksek önem dereceli dolaylı açıklar .NET 8 servis yamalarıyla kapandı.
- **Sayım ekranında "fark 0" hatası.** Bu turda eklenen ekranın doğrulamasında bulundu ve düzeltildi.

## 2. Doğrulama

| Ne | Sonuç |
|---|---|
| Birim + entegrasyon testleri | **668 / 668** geçti (P0 sonunda 605, denetimde 506). Gerçek SQL Server 2022'ye karşı koşuldu (`ESTOK_TEST_SQLSERVER`); CI'daki SQL Server servisinde de çalışırlar |
| Bu turda eklenen SQL Server testleri | Rapor sorguları ve TR günü · temiz DB'de her model kolonunun migration'la oluşması · eski formla kayıt 409 · aynı ürüne 20 + 40 paralel stok işlemi · rezervin altında sayım + bildirim · kes → iptal → yeniden kes · fatura kopyası · denetim kaydının transaction'la geri alınması · saklama/imha süreleri · KVKK dışa aktarma ve anonimleştirme · giriş kilidi |
| Büyük veri ölçümü (10 bin ürün, 1 milyon hareket, 50 bin fatura, 250 bin satır) | Kârlılık **11,4 sn → 0,22 sn** · satış trendi 365 gün **24 MB / 1,5 sn → 55 KB / 0,93 sn**, 30 gün 0,23 sn / 4,5 KB · en çok satanlar 365 gün 0,25 sn |
| Eşzamanlılık (EŞZ-04) | 20 paralel giriş, ardından aynı anda 20 çıkış + 20 Hızlı Satış: **0 red**, stok tutarlı (kilit kapatılınca aynı testte 20 girişin 5'i reddediliyor; denetimde 20'nin 8'i) |
| İzole önizleme ortamı (API + Blazor, demo verisi) — Playwright | **22 sayfa** (paket güncellemesinden sonra da): konsol hatası 0, CSP ihlali 0 · KVKK: aydınlatma metni, JSON indirme, onaylı silme · transfer (kaynak −2, hedef +2) · sayım: fark 0'da bilgi + pasif kaydet; rezervin altında sayım kaydedildi, bildirimde sipariş numarası · içe aktarma: üstte firma başlığı olan Excel'de başlık otomatik bulundu, elle başlık/sütun seçimi, 2 ürün fiyat ve barkoduyla eklendi, bozuk dosyada anlaşılır mesaj · kurulum sihirbazı (boş DB'de 0/5, demo verisinde tamam) |
| API duman testleri | Boşlukla hizalı PDF: başlık 2. satırda bulundu, çok kelimeli adlar ve fiyatlar doğru · fatura kopyası: müşteri adresi değişince kesilmiş faturanın PDF'inde **eski**, taslakta **yeni** adres (PDF metninden) |
| Operasyon script'leri (yerel tatbikat) | ÜRN-06: örnek müşteri kurulumu (ayrı compose projesi, volume, 22 migration, uygulama kullanıcısı, yedek + geri yükleme tatbikatı, sağlık kontrolü; API konteyneri SA şifresini almıyor), ardından kaldırıldı · GÜV-12: `MIGRATE_ONLY` temiz DB'yi kurup çıktı; `estok_app` ile `CREATE TABLE` reddedildi, API bu kullanıcıyla 7/7 duman testini geçti |
| Bağımlılık taraması (`dotnet list package --vulnerable`) | **Önce:** üretim projelerinde 7 açıklı dolaylı paket, 5'i yüksek önem (SqlClient 5.1.1, Azure.Identity 1.7.0, Caching.Memory 8.0.0, Formats.Asn1 8.0.0, Cryptography.Xml 8.0.0) · **Sonra:** yüksek önemli açık yok; yalnızca OpenTelemetry.Api 1.9.0 (orta) · güncel paketlerle 668 test, 22 sayfa, giriş ve fatura PDF'i yeniden doğrulandı |
| **Çalıştırılmadı** | 77 API uçtan uca + 70 Playwright arayüz testi (`tests/e2e`, `tests/ui`): bu turdaki davranış değişikliklerine göre güncellenip yeniden koşulmalı (§8) · CI (yalnızca `main`'e push/PR'da çalışıyor) |

## 3. Düzeltmeler

| ID | Ne değişti | Commit |
|---|---|---|
| OPS-10 | `.dockerignore`: `.env`, yedekler, `bin/obj`, testler ve raporlar build context'e girmiyor. | `7c80211` |
| FON-02 | Ürünü olan kategori / stoğu olan depo silinirken 500 yerine 400 + "önce ürünleri taşıyın" mesajı; doğrulama/bulunamadı/çakışma istisnaları tüm controller'larda middleware'e bırakılıyor. | `dfead9e` |
| FON-12 | Düşük stok tek kural: `minimum > 0 ve miktar < minimum` (raporlar, dashboard, liste, bildirimler). Büyük veride 1.211 kaydın 1.170'i gürültüydü. | `f2d84df` |
| OPS-18 | Başarısız giriş sayacı ve kilit veritabanında (`LoginAttempts`, atomik MERGE): restart'ta sıfırlanmıyor, kopyalar arasında ortak. | `ab9d2f1` |
| FON-06 | Hızlı Satış `Idempotency-Key` alıyor: ağ kopması sonrası tekrar gönderim ikinci satış oluşturmuyor, ilk satışın faturası dönüyor (atomik kısım P0'da). | `2b16243` |
| FON-11, PRF-03, PRF-04 | Satış raporları **kesilmiş satış faturası satırlarından** (iskonto sonrası, KDV hariç); iptal/taslak fatura ve manuel çıkış satış sayılmıyor; gün kovaları Türkiye günü. Kârlılık tek `GROUP BY` + `LEFT JOIN`. Satış trendi gün başına tek satır (en fazla 366); ürün kırılımı "En çok satanlar"da. | `c2c3e48`, `fdd1c4f` |
| FON-15 | İyimser kilit: ürün formu `CatalogVersion` (yalnızca fiyat/ad/kod vb. değişince artar; stok hareketi değiştirmez), müşteri formu `RowVersion` taşıyor. Arada değişmiş kayıt **409**; sürüm göndermeyen istemciler etkilenmiyor. | `acc387b`, `0178570` |
| EŞZ-04 | Stok işlemleri transaction başında ürün satırlarını `UPDLOCK` ile (artan Id sırası) kilitliyor: giriş, çıkış, transfer, sayım, iade, fatura kesme/iptal, Hızlı Satış, sipariş onay/iptal. Çakışma reddi yerine sıra. | `ef1ca36` |
| FON-14 | Sayım her zaman kaydediliyor; rezervin altında sayımda rezervasyonlar korunuyor, etkilenen onaylı siparişler için sistem bildirimi (ürün, depo, sayılan, ayrılmış, eksik, sipariş numaraları). | `c1bad04` |
| FON-04 | Sipariş–fatura bire-çok: iptal edilen faturanın sipariş bağlantısı korunuyor; "tek aktif fatura" veritabanında filtreli unique index. | `432d49c` |
| GÜV-09 | Merkezî denetim kaydı (EF interceptor): sipariş, fatura, stok hareketi, müşteri, firma profili, ürün katalog alanları; kim/IP, değişen alanlar eski → yeni. İş transaction'ı geri alınırsa kayıt da geri alınıyor. Müşteri ve fatura kopyasında kişisel veri değerleri yazılmıyor. | `ee54905` |
| GÜV-13 (CSP) | Blazor'da katı CSP (`script-src 'self'`, satır içi script/eval yok, `frame-ancestors 'none'`) ve güvenlik başlıkları; satır içi script'ler dosyalara taşındı; bileşenlere satır içi script/olay özniteliği eklenirse test düşüyor. | `34a0613` |
| ÜRN-06 | Müşteri başına ayrı kurulum: parametreli `docker-compose.prod.yml`, `docker-compose.customer.yml`, `scripts/provision-customer.sh` (rastgele sırlar, API'ye SA şifresi gitmeyen `api.env`, çakışma kontrolleri); yedek/geri yükleme/migration/sağlık script'leri müşteri bazında. `DEPLOY.md` §13. | `37e3072` |
| GÜV-17 (kod) | Telegram'a müşteri adı/adresi gitmiyor · saklama/imha işçisi (refresh token 30 g, bildirim 180 g, denetim 730 g …) · müşteri kişisel veri dışa aktarma (JSON) ve onaylı anonimleştirme (kesilmiş faturası varsa vergi mevzuatı gereği red) · `/kvkk` aydınlatma metni şablonu. | `3f544d2` |
| UI-21 | `/stock-movements/transfer` ve `/stock-movements/count` ekranları; sayımda "sistemde X (ayrılmış Y) → sayılan Z; fark ±D" özeti, 0 adet sayım; fark 0 iken kaydet pasif ve bilgi mesajı. | `d3518fe`, `2a79291` |
| ÜRN-05 | `/admin/setup` kurulum sihirbazı (firma, depo, kategori, ürün, açılış stoğu zorunlu; kullanıcı, müşteri isteğe bağlı; numara biçimi bilgi); ana sayfada yöneticiye "x/5" hatırlatması. | `39d711b` |
| İÇE-03, İÇE-04 | Başlık satırı ilk 15 satırda aranıyor (üstteki firma/liste başlığı ne başlık ne ürün); dosya seçilince **ön izleme**, başlık satırı ve sütun eşlemesi seçimi (`POST /api/product-import/preview`). PDF satırları kelime aralığından sütunlara ayrılıyor. "Stok No", "Tanım" gibi yaygın başlıklar tanınıyor; başlıksız satırda 12–14 haneli rakam barkod. | `5b13b2b` |
| GÜV-12 (kod) | API'de `MIGRATE_ONLY=true` modu; `scripts/migrate.sh` (doğrulanmış yedek → migration); `init-db-user.sql` yalnızca okuma/yazma/çalıştırma yetkisi; compose'ta isteğe bağlı `APP_DB_USER/APP_DB_PASSWORD`. | `f0115dd` |
| OPS-20 (kod) | Compose servislerinde log rotasyonu (5 × 20 MB); `scripts/health-alert.sh`: konteyner, `/health`, disk, son yedeğin yaşı → Telegram (sorun başlayınca ve düzelince). | `d0db889` |
| PRF-01 (kod) | API ve Blazor'da uyarlanabilir sunucu GC'si (DATAS): bekleme belleği yüke göre küçülüyor. | `a466fae` |
| ÜRN-03 (kod) | `AutoMapper__LicenseKey` ve `QuestPdf__License` yapılandırmadan. | `3eae4c3` |

## 4. Ek düzeltmeler (P1 listesi dışında)

| Konu | Ne değişti | Commit |
|---|---|---|
| Şema kayması (yeni bulgu) | `Users.PermissionsJson`, `Users.LastLoginAt`, `StockMovements.CreatedByUsername`, `StockMovements.IpAddress`, `SalesOrders.FulfillmentStatus` hiçbir migration'da yoktu, yalnızca açılıştaki SQL ekliyordu: `dotnet ef database update` / `MigrateAsync` ile kurulan temiz veritabanında ilk stok hareketi "Invalid column name" ile düşüyordu. Idempotent migration (canlıda kolonlar zaten var) + her model kolonunu kontrol eden test. | `84beb9f` |
| FON-13 kalan kısım | Kesimde (normal kesim ve Hızlı Satış) firma profili ve müşteri kimliği faturaya JSON olarak yazılıyor; PDF kesilmiş faturada bu kopyayı, taslakta güncel kaydı kullanıyor. Denetim kaydı kopyayı yazmıyor; KVKK dışa aktarmasında var, anonimleştirmede taslak/iptal faturadaki kopya siliniyor. | `dc1ca34` |
| Bağımlılık güvenlik açıkları | Microsoft paketleri 8.0.0 → **8.0.31** (.NET 8 servis sürümü: EF Core, JwtBearer, DataProtection, HealthChecks, Http.Polly, OpenApi ve test paketleri). Dolaylı olarak SqlClient, Azure.Identity, Caching.Memory, Asn1, Cryptography.Xml ve IdentityModel yamalı sürümlere geçti. | `2249334` |

## 5. Deploy öncesi bilinmesi gereken davranış değişiklikleri

1. **Yedi yeni migration** (`AddLoginAttempts`, `AddIdempotencyRecords`, `AddStartupOnlySchemaColumns`, `AddCustomerRowVersion`, `AddProductCatalogVersion`, `InvoiceOrderOneToMany`, `AddInvoicePartySnapshots`; projede toplam 23). CD hâlâ migration çalıştırmıyor (OPS-05). Önerilen sıra: `scripts/migrate.sh` (doğrulanmış yedek → `MIGRATE_ONLY`) → yeni sürüm. `AddStartupOnlySchemaColumns` canlıda kolonlar olduğu için bir şey değiştirmez.
2. **Rapor rakamları değişir (bilinçli):** satış = kesilmiş faturalar, iskonto sonrası, KDV hariç; manuel "Çıkış" satış değil; gün sınırı Türkiye saati. Satış trendi gün başına tek satır. "Kârlılık" maliyet içermez (ürünlerde maliyet tutulmuyor): gelir ve gerçekleşen ortalama satış fiyatı; ekranda not var.
3. **409 "Kayıt aynı anda başka bir işlemle değiştirildi":** ürün veya müşteri formu açıkken başkası aynı kaydı kaydettiyse. Kullanıcı sayfayı yenileyip tekrar kaydeder. Formdayken yapılan satış (stok değişimi) ürün formunu reddettirmez.
4. **Stok işlemleri aynı ürün için sıraya girer** (reddedilmez). Çok yoğun anlarda yanıt süresi biraz uzayabilir.
5. **Sayım:** rezervin altında sayım kaydedilir; kullanılabilir stok **eksi** görünebilir (ör. −2) ve ilgili onaylı siparişler için bildirim düşer. Sistemle aynı sayım kaydedilmez (fark yok).
6. **Fatura:** iptal edilen faturanın sipariş bağlantısı kalır; siparişe yeniden fatura kesilebilir; aynı anda tek aktif fatura (veritabanı kuralı). Kesilmiş faturanın satıcı/alıcı bilgisi donar. **Bu sürümden önce kesilmiş faturalarda kopya yok**; onların PDF'i güncel kayıttan basılmaya devam eder.
7. **Denetim kaydı büyür:** sipariş, fatura, stok hareketi, müşteri, firma profili ve ürün katalog değişiklikleri otomatik yazılır; 730 gün sonra silinir.
8. **CSP:** arayüze satır içi script (analitik, canlı destek kodu vb.) eklenemez; dosyaya taşınmalı veya CSP bilinçli genişletilmeli.
9. **Saklama/imha işçisi** 6 saatte bir çalışır: refresh token 30 gün, Telegram kuyruğu 30, bildirim 180, denetim kaydı 730, giriş denemesi ve tekrar koruması anahtarı 1 gün (`DataRetention` bölümü; 0 = süresiz). Fatura/sipariş/stok kayıtlarına dokunmaz. Değerler firmanın saklama politikasına göre gözden geçirilmeli.
10. **Giriş kilidi** artık restart'ta sıfırlanmaz; kilitli kullanıcı süresinin dolmasını bekler.
11. **İçe aktarma:** dosya seçilince ön izleme açılır; başlık satırı otomatik bulunur, gerekirse elle seçilir. Yeni uç: `POST /api/product-import/preview`.
12. **Telegram bildirimlerinde** müşteri adı ve adresi yok (sipariş no, tarih, ürünler, çalışan).
13. **Yeni yapılandırma anahtarları:** `MIGRATE_ONLY`, `APP_DB_USER` / `APP_DB_PASSWORD`, `CONTAINER_PREFIX`, `API_ENV_FILE`, `BACKUP_HOST_DIR`, `ENV_FILE` (script'ler), `AutoMapper__LicenseKey`, `QuestPdf__License`, `DataRetention__*`. Hepsinin varsayılanı bugünkü davranışı korur.
14. **Paketler** .NET 8 servis sürümüne (8.0.31) çekildi; imaj yeniden derlenmeli (zaten her deploy'da derleniyor).

## 6. Büyük (L) işler — onayınızı bekliyor

| ID | İş | Neden | Tahmini kapsam |
|---|---|---|---|
| OPS-17 | .NET 10 LTS'e geçiş | .NET 8 desteği **10 Kasım 2026**'da bitiyor; sonrasında güvenlik yaması gelmez. Bu turda 8.0.31 yamalarıyla bilinen açıklar kapandı, süre sorunu duruyor. | `net10.0`, paketler 10.x, EF Core 10 sorgu davranışı, Docker imajları, CI; ardından tam regresyon. ~1–2 gün |
| FON-18 | Ondalık miktar + birim | Metre, m², kg satışı yapılamıyor (miktarlar tam sayı). | Ürün/stok/hareket/sipariş/fatura miktarları `decimal`, birim tablosu, veri dönüştüren migration, ekranlar, raporlar, PDF. ~3–5 gün |
| ÜRN-04 | Firma ayarları ekranı | Numara biçimi, KDV seti, para birimi, birimler, saat dilimi kodda sabit; her müşteri için kod değişikliği gerekir. | Ayar tablosu + ekran + servislerin ayarı okuması. ~2–3 gün |
| GÜV-13 (BFF) | Çerez tabanlı oturum (HttpOnly) | Token'lar hâlâ tarayıcının `sessionStorage`'ında; CSP riski azalttı ama kaldırmadı. Sayfa düzeyinde `[Authorize(Policy)]` da bununla mümkün olur. | Giriş, yenileme, çıkış ve SignalR akışının yeniden yazılması + test. ~2–4 gün |

## 7. Sunucu / deploy işleri (sonra yapılacak)

| # | İş | Bulgu |
|---|---|---|
| 1 | CD: imajı registry'de (GHCR) derleme, test edilen SHA'yı deploy etme, `/health` kapısı, otomatik geri dönüş | OPS-12 |
| 2 | Dış izleme (Uptime Kuma vb.) ve `health-alert.sh` için cron (5 dk), Telegram operasyon sohbeti | OPS-20 |
| 3 | Sunucuda `estok_app` kullanıcısı (`glastok.sh init-db-user`), API'nin bu kullanıcıya geçmesi; migration'ların `migrate.sh` ile | GÜV-12 |
| 4 | Demo sunucusunda Blazor bellek limiti (1 GB, sunucu bütçesine göre) | PRF-01 |
| 5 | AutoMapper lisans anahtarı (küçük firmalar için ücretsiz Community) ve QuestPDF lisans koşullarının teyidi | ÜRN-03 |
| 6 | Aydınlatma metninin hukukçu kontrolü, VERBİS, veri işleme sözleşmeleri; sunucuda `DataRetention` değerleri | GÜV-17 |
| 7 | İlk gerçek müşterinin `provision-customer.sh` ile ayrı kurulumu (port, alan adı, Plesk/nginx proxy) | ÜRN-06 |
| 8 | Demo kurulumunda API'ye SA şifresi hâlâ `.env` ile gidiyor; `API_ENV_FILE` ile ayrı `api.env`'ye geçirilmeli | ÜRN-06, GÜV-12 |
| 9 | P0'dan kalanlar: canlı DB → SQL Server 2022, başarısız deploy incelemesi, CD'ye migration adımı, sunucu dışı yedek, şifre/token rotasyonu, PR #9 | [09](09-P0-DUZELTMELERI.md) §5 |

## 8. Açık kalan diğer işler

- **Uçtan uca ve arayüz test paketleri** (`tests/e2e`, `tests/ui`): bu turdaki bilinçli davranış değişikliklerine (rapor kaynağı, 409, sayım, fatura bire-çok, içe aktarma ön izlemesi) göre güncellenip yeniden koşulmalı; ardından CI'a job olarak eklenmeli (yol haritası #24).
- **CI'da bağımlılık taraması:** `dotnet list package --vulnerable` adımı (.NET 10 geçişiyle birlikte).
- **OpenTelemetry.Api 1.9.0 (orta önem)** beta Prometheus dışa aktarıcısından geliyor; OpenTelemetry SDK paketleriyle birlikte güncellenmeli (.NET 10 geçişinde). Test projesindeki iki eski dolaylı paket (System.Net.Http 4.3.0, System.Text.RegularExpressions 4.3.0) yalnızca testlerde kullanılıyor, uygulamayla dağıtılmıyor.
