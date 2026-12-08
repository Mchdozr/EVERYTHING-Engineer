# GlaStok (EstokDemo) — Canlıya Hazırlık Denetim Raporu

> **Ne yapıldı / en büyük 3 risk:**
>
> Uygulamanın en son hâli (`cursor/admin-product-file-import-8198`, `e35dd69` + PR #9 düzeltmesi) üretim bellek limitleriyle yerel Docker'da ayağa kaldırıldı. Üzerinde şunlar çalıştırıldı: 506 birim testi (hepsi geçti), 77 API uçtan uca testi (eşzamanlılık dahil; 41 geçti / 36 kaldı), 70 arayüz testi (57 geçti / 13 kaldı), k6 yük testi, rate limit, yedek/geri yükleme ve yeniden başlatma testleri; ayrıca kod, CI/CD ve git geçmişi incelendi.
>
> **En büyük 3 risk:**
> 1. **Yedeklemenin sessizce hiç çalışmaması.** Script her durumda "başarılı" diyor.
> 2. **Gerçek kullanımda sistemin bozulması.**
>    - Rate limit tüm şirkete tek kota olarak uygulanıyor; 3 kullanıcıda rapor sayfalarının yarısı hata veriyor.
>    - Eşzamanlı işlemlerde fatura/sipariş numarası çakışıyor ve 500 hatası alınıyor.
>    - Kullanıcı gerçek hatalar yerine "Sunucuya ulaşılamadı" görüyor.
> 3. **Firma kimliği ve erişim kontrolünün yanlış olması.**
>    - Fatura PDF'i sabit "Demo Firma A.Ş." basıyor ve alıcı bilgisi içermiyor.
>    - Admin şifresi her yeniden başlatmada `.env` değerine dönüyor.
>    - Pasif yapılan kullanıcı 120 dakikaya kadar işlem yapabiliyor.

**Tarih:** 9 Ekim 2026 · **Dal:** `claude/pricing-strategy-Q3nNv` · **Kapsam dışı:** e-Fatura entegrasyonu.

> **Güncelleme (düzeltmeler):** 33 P0'dan 27'si kodla kapatıldı, 3'ünün kod kısmı bitti, 3'ü sunucu işi olarak kaldı. Ayrıntı, doğrulama ve deploy notları: [09 P0 düzeltmeleri](09-P0-DUZELTMELERI.md). Aşağıdaki bulgu tabloları denetim anındaki durumu gösterir.

**Ayrıntılı raporlar:**
- [01 Kapsam, ortam ve yöntem](01-KAPSAM-ORTAM-VE-YONTEM.md)
- [02 Fonksiyonel](02-FONKSIYONEL-TESTLER.md)
- [03 Eşzamanlılık](03-ESZAMANLILIK-VE-VERI-BUTUNLUGU.md)
- [04 Performans ve sınırlar](04-PERFORMANS-VE-SINIRLAR.md)
- [05 Güvenlik](05-GUVENLIK-VE-YETKI.md)
- [06 Arayüz](06-ARAYUZ-TESTLERI.md)
- [07 Operasyon](07-OPERASYON-VE-SUREKLILIK.md)
- [08 Çok firma ve ürünleşme](08-COK-FIRMALI-SATIS-VE-URUNLESME.md)
- [09 P0 düzeltmeleri](09-P0-DUZELTMELERI.md)

**Önem seviyeleri:**
- **P0:** Ledajans canlıya geçmeden önce düzeltilmeli.
- **P1:** canlıdan sonraki ilk haftalarda veya ikinci müşteriden önce düzeltilmeli.
- **P2:** iyileştirme.

**Effort:**
- **S:** küçük, yerel değişiklik.
- **M:** birden çok katman veya migration gerektirir.
- **L:** kapsamlı veya mimari değişiklik.

---

## 1) Yönetici özeti

**Şu an canlıya alınır mı? → Koşullu (bugünkü hâliyle: Hayır).** Aşağıdaki P0 maddeleri kapatılınca Ledajans için **Evet**. Çekirdek iş mantığı sağlam; engelleyiciler operasyon, hata yönetimi ve yapılandırma tarafında.

1. **Veri doğruluğu büyük ölçüde sağlam.** 15 eşzamanlılık senaryosunda ve 60 işlemlik kaos testinde negatif stok, kayıp güncelleme, çift fatura veya hareket defteri sapması **hiç görülmedi**. İki istisna var:
   - depo transferi başka siparişin rezervasyonunu tüketiyor (EŞZ-05);
   - eski veriyle açık kalmış bir form, başka kullanıcının değişikliğini ezebiliyor (FON-15).
2. **Ama çakışma anları kullanıcıya kötü yansıyor.**
   - Çift tıklama ve yarışlar **HTTP 500** ile bitiyor.
   - 20 paralel fatura oluşturmada 8'i, 200 sanal kullanıcıda faturaların %5,9'u numara çakışmasıyla düşüyor.
3. **Rate limit tüm şirkete tek kota olarak uygulanıyor.** Limiter kimlik doğrulamadan önce çalışıyor ve bütün kullanıcılar Blazor'un IP'sinden geliyor. Production ayarlarıyla:
   - 3 kullanıcıda sayfaların **%19'u**, 5 kullanıcıda rapor sayfalarının **%74'ü** "Sunucuya ulaşılamadı" hatası veriyor.
4. **Ham kapasite yeterli.** Limiter kapalıyken 200 sanal kullanıcıda 184 istek/sn, p95 136 ms. Hiçbir uçta N+1 sorgu yok. Darboğaz donanım değil, yapılandırma. Yıllarca kullanımı simüle eden 1 milyon hareketlik veride çoğu uç hâlâ hızlı; ancak kârlılık raporu 12,7 sn, satış trendi 24 MB yanıt dönüyor (PRF-03/04).
5. **Yedekleme hiç çalışmıyor ve fark edilmiyor.** `backup.sh` hata alsa da "Backup successful" yazıyor; Express sürümünde sıkıştırmalı yedek desteklenmiyor; klasöre yazma izni yok. Doğru prosedür test edildi ve çalışıyor.
6. **Kurulum ve dağıtım kırık.**
   - `main` dalında boş veritabanına kurulum çöküyor (PR #9 bu dalda düzeltildi).
   - Otomatik deploy migration çalıştırmıyor.
   - Son iki canlı deploy başarısız olmuş.
   - Canlı veritabanı emekliye ayrılmış Azure SQL Edge (Developer lisansı).
7. **Fatura PDF'i bu hâliyle kullanılamaz.** Satıcı bloğu sabit "Demo Firma A.Ş. / VKN 1234567890". Alıcının VKN'si ve adresi basılmıyor. Tarih UTC olduğu için gece yarısından sonra kesilen faturalar önceki günü gösteriyor.
8. **Erişim kontrolünde ciddi açıklar.**
   - Pasif yapılan kullanıcı ve geri alınan izin token süresi dolana kadar (≤120 dk) çalışmaya devam ediyor.
   - `X-Client-IP` başlığıyla login kilidi atlatılabiliyor.
   - Admin şifresi her yeniden başlatmada `.env` değerine dönüyor.
   - Arayüzden çıkış yapılınca refresh token iptal edilmiyor.
9. **Rol şablonları iş kuralıyla çelişiyor.** Kıdemli Satış sipariş onaylayamıyor; Satış başkasının onaylı siparişini iptal edebiliyor; Depo fiyatları görüyor; CSV dışa aktarma izni kontrol edilmiyor.
10. **Hata mesajları kayboluyor.**
    - Beklenmeyen hatalar **HTTP 200** olarak dönüyor.
    - Arayüz API'nin anlamlı mesajlarını ("Yetersiz stok") atıp "Sunucuya ulaşılamadı" gösteriyor.
    - Yanlış şifrede hiç mesaj çıkmıyor.
11. **Kullanımda hemen fark edilecek hatalar.**
    - Genel arama (Ctrl+K) her sorguda 500 dönüyor.
    - Mobilde menü kullanılamıyor.
    - Hızlı Satış stok aşımında taslak fatura bırakıyor.
    - Depo transferi başka siparişin rezervasyonunu tüketiyor.
12. **Yeni Excel/PDF içe aktarma veri bozabilir.**
    - 0,125 TL'lik fiyat 125 TL olarak kaydediliyor.
    - Tek bir mükerrer barkod tüm işlemi yarıda kesiyor.
    - Başlık satırları ürün olarak kaydediliyor.
    - Düz metin PDF'ler yanlış okunuyor.
13. **Çok firmaya satışa hazır değil.** Kodda tenant kavramı yok. Marka, numara formatı, KDV ve domain sabit. Öneri: ilk 1–10 müşteri için **müşteri başına ayrı stack + otomasyon** (§4).
14. **LED sektörü için ürün eksikleri.**
    - Miktarlar sadece tam sayı ve birim yok; metre veya m² ile satış yapılamıyor.
    - Maliyet ve gerçek kâr hesabı yok.
    - Depolar arası transfer ve stok sayım ekranı yok.
15. **Platform desteği.** .NET 8'in desteği **10 Kasım 2026**'da bitiyor; .NET 10'a geçiş planlanmalı.

---

## 2) Bulgu tablosu

Kanıtta geçen "T:" ifadesi, bulguyu yeniden üreten testi gösterir (`tests/e2e/*` veya `tests/ui/*`).

### 2.1 Kurulum, operasyon, yedekleme

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| KUR-01 | P0 | Kurulum | Boş veritabanında 12. migration'da `DROP INDEX` hatası (SQL 3701) alınıyor ve API açılmıyor. | Test stack'inde çalıştırıldı. `…_OptimizeHighVolumeReadIndexes.cs` | PR #9'u `main`'e alın; CI'a gerçek SQL Server'da "boş DB'den migration" testi ekleyin. | S |
| OPS-01 | P0 | Yedek | `backup.sh` T-SQL hatasında da "Backup successful" yazıyor ve eski yedekleri silme adımına geçiyor. | `scripts/backup.sh:15-23`, iki kez çalıştırıldı | `sqlcmd -b`, çıkış kodu ve dosya kontrolü, başarısızlık alarmı. | S |
| OPS-02 | P0 | Yedek | Express sürümünde `WITH COMPRESSION` desteklenmiyor (hata 1844); bu yapılandırmayla hiç yedek alınamıyor. | Çalıştırıldı | `COMPRESSION` kaldırılsın, `CHECKSUM` + `RESTORE VERIFYONLY` eklensin. | S |
| OPS-03 | P0 | Yedek | Yedek klasörü root sahipli; SQL Server (uid 10001) yazamıyor (hata 3201). | Çalıştırıldı; `deploy-prod.sh:9` | `chown 10001` yapın veya adlandırılmış volume kullanın. | S |
| OPS-04 | P0 | Yedek | Sunucu dışı kopya, geri yükleme prosedürü ve cron kontrolü yok. | `DEPLOY.md`, repo'da RESTORE yok | rclone/restic ile şifreli dış kopya; aylık geri yükleme tatbikatı (07 §2'deki prosedür test edildi). | M |
| OPS-05 | P0 | Deploy | CD migration çalıştırmıyor (`ENABLE_AUTO_MIGRATION` varsayılanı false). PR #6 şeması canlıya çıkarsa uygulama kırılır. | `deploy-prod.sh:13-16`, `Program.cs:504-508` | Deploy sırası: yedek → migration bundle → başlatma; bekleyen migration varsa uygulama açılmasın. | M |
| OPS-06 | P0 | Deploy | Son iki canlı deploy (1–2 Eylül) "exit 1" ile bitmiş. | GitHub Actions geçmişi | Sunucuda çalışma kopyası kirli mi kontrol edin; test edilen SHA'yı deploy edin. | S |
| OPS-07 | P0 | Altyapı | Canlı veritabanı Azure SQL Edge 1.0.7 (Developer): 30.09.2025'te emekliye ayrıldı, üretim lisansı yok. | `docker-compose.plesk.yml:16,21` | Temiz bir SQL Server 2022 Express kurulumu; CU etiketi sabitlenmiş imaj. | M |
| OPS-14 | P0 | Kimlik | Admin şifresi her API açılışında `ADMIN_PASSWORD` değerine sıfırlanıyor; müşterinin değiştirdiği şifre kayboluyor. | Değiştir → restart → yeni şifre 401, env şifresi 200 | Sıfırlama yalnızca tek seferlik bir bayrakla yapılsın. | S |
| OPS-15 | P0 | Kimlik | İlk migration sabit BCrypt hash'li `admin` hesabı ekliyor; `ADMIN_PASSWORD` verilmezse git geçmişindeki eski şifre geçerli kalıyor. | `…_InitialCreate.cs:171-174` | Seed admin'i etkisizleştirin; boş DB'de `ADMIN_PASSWORD` yoksa uygulama açılmasın. | S |
| OPS-16 | P0 | Veri | Üretim compose'unda `FORCE_DEMO_RESEED` tanımlı (tüm iş verisini siliyor); `plesk-recover.sh` DB volume'ünü siliyor. | `docker-compose.prod.yml:54-55`, `plesk-recover.sh:12` | Üretimde bu anahtarları reddedin; yıkıcı script'lere koruma ekleyin. | S |
| OPS-17 | P1 | Platform | .NET 8 desteği 10.11.2026'da bitiyor; paketler 8.0.0'a sabit. | csproj dosyaları | .NET 10 LTS'e geçiş; CI'a `dotnet list package --vulnerable`. | L |
| OPS-18 | P1 | Güvenlik | Login kilidi bellekte; her restart'ta sıfırlanıyor ve birden fazla kopya arasında paylaşılmıyor. | Kilitli kullanıcı restart sonrası 200 aldı | Dağıtık önbellek veya DB tabanlı sayaç. | S |
| OPS-12 | P1 | Deploy | İmaj canlı sunucuda derleniyor; sağlık kontrolü ve geri dönüş (rollback) yok. | `deploy-production.yml` | Registry (GHCR) + `/health` kapısı + rollback. | M |
| OPS-10 | P1 | Deploy | `.dockerignore` yok; `.env`, yedekler ve `bin/obj` build context'e giriyor. | Repo | `.dockerignore` ekleyin. | S |
| OPS-20 | P1 | İzleme | Log rotasyonu, merkezî log ve 5xx/yedek/disk alarmı yok. | Compose'ta `logging:` yok | Uptime Kuma + log rotasyonu + Telegram ile operasyon alarmı. | M |
| OPS-19 | P2 | Test altyapısı | `PerformanceDataSeeder` SQL Server'da hemen çöküyor: `Products` adlı CTE kendi tablosuna referans veriyor. Repodaki performans ölçüm altyapısı kullanılamıyor. | `PerformanceDataSeeder.cs:248` | CTE'yi yeniden adlandırın (ör. `PerfProducts`). | S |
| OPS-09 | P2 | Kurulum | Development dışında en az bir gerçek CORS origin'i tanımlanmadan API başlamıyor (doğru davranış, ama dokümante değil). | Çalıştırıldı | Kurulum belgesine ekleyin. | S |
| OPS-11 | P2 | Repo | Kök `.gitignore` yeni dosyaları sessizce yutuyor (`PLESK-HANDOFF.md` kaybı). | `.gitignore:6` | Beyaz liste yerine kara liste yaklaşımı. | S |
| OPS-13 | P2 | Log | Telegram token'ı HTTP istek loglarına düşüyor olabilir (doğrulanmadı). | `TelegramService.cs:82,114` | `System.Net.Http` log seviyesini `Warning` yapın. | S |
| OPS-21 | P2 | Sürüm | Sürüm numarası, git tag ve CHANGELOG yok. | `git tag` boş | Arayüzde sürüm gösterimi + semver. | S |

### 2.2 İş kuralları ve fonksiyonel

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| FON-01 | P0 | Arama | Genel arama (Ctrl+K) her sorguda 500 dönüyor: value object `.Value` ifadesi SQL'e çevrilemiyor. | T: `01-core-flows`; `SearchService.cs:52-72` | Value-converted property ile karşılaştırma; gerçek SQL'e karşı entegrasyon testi. | S |
| FON-03 | P0 | Fatura | Doğrudan faturaya `salesOrderId` verilerek siparişten-fatura kuralları atlanıyor (3 adetlik sipariş 1 TL'lik faturayla kapanıyor). | T: `02-sales-invoice`; `InvoiceService.cs:89` | `POST /api/invoices` `salesOrderId` kabul etmesin. | S |
| FON-13 | P0 | Fatura | PDF satıcı bloğu sabit ("Demo Firma A.Ş., VKN 1234567890"); alıcı VKN, vergi dairesi ve adresi basılmıyor. | `InvoicePdfService.cs:55-60`, `InvoiceMappingProfile.cs:22` | Satıcıyı `CompanyProfile`'dan, alıcıyı fatura anındaki kopyadan (snapshot) basın. Yasal fatura değilse "Proforma / Sipariş özeti" ibaresi. | M |
| FON-10 | P0 | Fatura | PDF tarihi UTC basılıyor; TR saatiyle 00:00–03:00 arası faturalar önceki günü gösteriyor. | `InvoicePdfService.cs:76` | `TurkeyTime.UtcToTurkey`. | S |
| FON-02 | P1 | Ana veri | Ürünü olan kategoriyi veya stoğu olan depoyu silmek 500 + genel mesaj veriyor. | T: `01-core-flows`; `CategoriesController.cs:189-231` | `ValidationException` → 400 + mesaj. | S |
| FON-04 | P1 | Fatura | Yeniden faturalamada iptal edilen faturanın sipariş bağlantısı (`SalesOrderId`) NULL'a çekiliyor; denetim izi kayboluyor. | T: `02-sales-invoice`; `InvoiceConfiguration.cs:37-40` | Bire-çok ilişki + aktif fatura için filtreli unique index. | M |
| FON-05 | P1 | Fatura | KDV oranı doğrulanmıyor: %25, %8, %18 kabul ediliyor. | T: `02-sales-invoice` | Firma bazlı KDV listesi (0/1/10/20). | S |
| FON-06 | P1 | Hızlı Satış | "Oluştur → kes" atomik değil; başarısız denemeler sahipsiz taslak ve numara boşluğu bırakıyor. | T: `02`, `03`; UI-02 | Tek transaction'da checkout ucu + idempotency anahtarı. | M |
| FON-11 | P1 | Rapor | Satış trendi UTC güne göre gruplanıyor; tutar güncel fiyattan hesaplanıyor; manuel çıkış satış sayılıyor; "kârlılık" maliyet içermiyor. | `StockMovementRepository.cs:209-254, 392-433` | Fatura satırlarından TR saatiyle hesaplayın. | M |
| FON-12 | P1 | Rapor | Düşük stok tanımı `<=` ve min stok 0 olanları da kapsıyor: 1.211 kaydın 1.170'i gürültü. Bildirim tarafı min 0'ı hariç tutuyor; iki tanım tutarsız. | T: `06-scenarios`; `StockLevelRepository.cs:283-297` | `MinStockLevel > 0 && Quantity < MinStockLevel`, tek tanım. | S |
| FON-14 | P1 | Stok | Fiziksel sayım rezerve miktarın altında çıkınca düzeltme kaydedilemiyor ("Yetersiz kullanılabilir stok"); sistem gerçeklikten kopuyor. | T: `06-scenarios` KURAL-01 | Sayım düzeltmesi her zaman kaydedilsin; etkilenen siparişler işaretlensin. | M |
| FON-15 | P1 | Eşzamanlılık | Eski formla kaydetme diğer kullanıcının değişikliğini eziyor (fiyat 250 → 100). Güncelleme DTO'larında sürüm (rowversion/ETag) yok. | T: `06-scenarios` KURAL-03 | DTO'ya `RowVersion` / `If-Match` ekleyin, çakışmada 409. | M |
| FON-18 | P1 | Ürün | Miktarlar `int`, birim yok: metre veya m² satış yapılamıyor. | `Product.cs`, `StockLevel.cs` vb. | Ondalık miktar + birim tablosu. | L |
| FON-07 | P2 | Satış | Taslak siparişte stok kontrolü sadece arayüzde. | T: `02` | Kural sunucuda da olsun. | S |
| FON-08 | P2 | Ürün | Mükerrer barkod mesajı "mükerrer kod" diyor; pasif ürünün barkodu genel bir 409 veriyor. | T: `01`, `06` | Alan bazlı 409 mesajı. | S |
| FON-09 | P2 | Fatura | Sıfır fiyatlı satır için tanımlı bir kural yok. | T: `02` | İş kuralı kararı / yetki. | S |
| FON-16 | P2 | Ürün | Pasif ürün yeniden aktifleştirilemiyor (404); kodu ve barkodu kalıcı olarak kullanılamaz hâle geliyor. | T: `06` KURAL-02 | "Aktifleştir" işlemi. | S |
| FON-17 | P2 | Satış | İptal ile kesme yarışında iptal edilen siparişe bağlı taslak fatura kalıyor. | T: `06` YARIŞ-02 | Sipariş iptalinde taslak fatura silinsin. | S |

### 2.3 Eşzamanlılık

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| EŞZ-01 | P0 | Numara | Fatura/sipariş numarası `MAX+1` ile alınıyor; kilit insert'ten önce bırakılıyor. 20 paralel istekte 8–9 adet 500; 200 sanal kullanıcıda %5,9. | T: `03` CONC-06/07; k6 | Sayaç tablosu (`UPDATE … OUTPUT`) ile aynı transaction içinde boşluksuz numara. | M |
| EŞZ-02 | P0 | Hata yönetimi | `DbUpdateConcurrencyException` controller'larda 500'e dönüyor (kes/iptal/onay çift tıklaması, ürün güncelleme, onay–iptal, satış–sayım yarışları). | T: `03` CONC-05/08/09/14, `06` YARIŞ-01/04 | 409 + idempotent durum geçişleri ("zaten kesildi"). | M |
| EŞZ-05 | P0 | Stok | Transfer, başka siparişin rezervasyonunu tüketiyor; onaylı sipariş faturalanamıyor. İptaldeki clamp mantığı bu hatayı diğer siparişlere yayabiliyor. | T: `03` CONC-11; `InventoryService.cs:301` | `consumeReservation: false`. | S |
| EŞZ-03 | P1 | Ana veri | Aynı ad/kodla paralel kategori/depo oluşturma 500 veriyor. | T: `03` CONC-13 | Unique ihlali → 409. | S |
| EŞZ-04 | P1 | Stok | Aynı ürüne yoğun yazmada işlemlerin %40'ı "eşzamanlı güncelleme hatası" ile reddediliyor (3 deneme, jitter yok). | T: `03` CONC-02/15 | Koşullu atomik `UPDATE` veya `UPDLOCK`. | M |

### 2.4 Güvenlik ve yetki

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| GÜV-14 | P0 | Rate limit | Limiter kimlik doğrulamadan önce çalışıyor; tüm UI kullanıcıları tek kota paylaşıyor (raporlar 15/dk, ürün listesi 30/dk, genel 240/dk). 3 kullanıcıda sayfaların %19'u, 5 kullanıcıda rapor sayfalarının %74'ü hata veriyor. | Production + 2. Blazor ile tarayıcı testi (04 §4); `Program.cs:495-497` | `UseRateLimiter`'ı auth'tan sonraya alın, kullanıcı bazlı partition. | S |
| GÜV-01 | P0 | Kimlik | `X-Client-IP` başlığı değiştirilerek login rate limit'i ve IP kilidi atlatılıyor (0/25 engellendi). | T: `04-security` | Başlığa yalnızca Blazor/proxy'den gelince güvenin; nginx'te başlığı ezin. | S |
| GÜV-02 | P0 | Kimlik | Pasif yapılan kullanıcı ≤120 dk okuma ve yazma yapabiliyor. | T: `04-security` | Kısa access token (10–15 dk) + güvenlik damgası (security stamp) kontrolü. | M |
| GÜV-04 | P0 | Yetki | Kıdemli Satış sipariş onaylayamıyor; onayı sadece Kıdemli Depo ve Admin yapabiliyor (şablon açıklamasıyla çelişiyor). | T: `04-security` matris; `UserPermissionsTemplates.cs:79-89` | Rol şablonlarını tek kaynakta, iş kuralına göre düzeltin. | S |
| GÜV-08 | P0 | API | Beklenmeyen istisnalar HTTP 200 + gövdede `statusCode:500` dönüyor; istemci başarılı sanıyor. | T: `04`, `05`; `GlobalExceptionHandlerMiddleware.cs:126-130` | `default` dalında 500; `BadHttpRequestException` → 413. | S |
| GÜV-11 | P0 | Sırlar | `setup-server.sh` içinde gerçek görünen SA/JWT/admin şifreleri; git geçmişinde Telegram token. | Kod/geçmiş (değerler rapora alınmadı) | Rotasyon, token iptali, repodan temizleme. | S |
| GÜV-03 | P1 | Yetki | Geri alınan izin, token süresi dolana kadar kullanılabiliyor. | T: `04-security` | GÜV-02 ile aynı çözüm. | M |
| GÜV-05 | P1 | Yetki | Satış rolü başkasının onaylı siparişini iptal edebiliyor. | T: matris | Sahiplik ve durum kontrolü. | S |
| GÜV-06 | P1 | Yetki | CSV dışa aktarma `CanExportReports` iznine bakmıyor. | T: matris; `ReportsController.cs:103` | İzin kontrolü ekleyin. | S |
| GÜV-07 | P1 | Yetki | Depo rolü sipariş tutarlarını görüyor (DTO varsayılanı `true`). | T: `04-security` | Varsayılanı `false` yapın. | S |
| GÜV-09 | P1 | Denetim | Sipariş, fatura, stok hareketi, fiyat değişikliği ve firma profili denetim kaydına yazılmıyor. | T: `04-security` | EF `SaveChangesInterceptor` ile merkezî kayıt. | M |
| GÜV-12 | P1 | Veritabanı | Uygulama `sa` hesabıyla bağlanıyor. | Compose dosyaları | Müşteri başına en az yetkili SQL login. | S |
| GÜV-15 | P1 | Kimlik | Arayüzden çıkış sunucudaki refresh token'ı iptal etmiyor (refresh 200 dönmeye devam ediyor). | T: `ui/01-login`; `AuthService.cs` | `LogoutAsync` → `POST /api/auth/logout`. | S |
| GÜV-17 | P1 | KVKK | Aydınlatma metni, saklama/imha süresi, kişi bazlı dışa aktarma/silme yok; Telegram'a müşteri adı ve adres gidiyor. | 08 §4 | Asgari KVKK paketi. | M |
| GÜV-10 | P2 | Başlıklar | UI'da `X-Content-Type-Options`, `Referrer-Policy` ve CSP yok. | T: `04-security` | Başlıkları ekleyin. | S |
| GÜV-13 | P1 | Kimlik | Token'lar `sessionStorage`'da; UI'da CSP yok; refresh token 30 gün geçerli ve çıkışta iptal edilmiyor (GÜV-15). Bir XSS açığında çalınan token uzun süre kullanılabilir. Ayrıca `[Authorize]` HTTP seviyesinde kullanılamadığı için sayfa düzeyinde politika tabanlı yetki yok (`Pages/_Imports.razor` notu); bu tutarsız yetki davranışına yol açıyor (UI-04, UI-12). | T: `04`, `ui/06`; `_Imports.razor` | Blazor Server için cookie tabanlı oturum (BFF): HttpOnly cookie, token'lar sunucuda; böylece `[Authorize(Policy)]` sayfalarda kullanılabilir. Kısa ömürlü access token + CSP. | M |

### 2.5 Excel / PDF içe aktarma

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| İÇE-01 | P0 | İçe aktarma | Sayı hücresindeki 3 ondalıklı fiyat 1000 katına çıkıyor (0,125 → 125 TL). | T: `05-product-import`; `ProductFileParser.cs:83,286` | Sayı hücreleri `decimal` olarak okunsun. | S |
| İÇE-02 | P0 | İçe aktarma | Mükerrer barkod tüm işlemi 409 ile kesiyor; önceki satırlar kaydedilmiş, sonrakiler kaybolmuş oluyor. | T: `05`; `ProductFileImportService.cs:84` | Barkod ön kontrolü + satır bazında hata. | S |
| İÇE-03 | P1 | İçe aktarma | Başlık algılama yalnızca ilk satıra bakıyor; başlık cümlesi sütunları kaydırıyor veya başlık satırı ürün oluyor. | T: `05` | Ön izleme + başlık satırı ve sütun eşlemesi seçimi. | M |
| İÇE-04 | P1 | İçe aktarma | Düz metin (boşlukla hizalı) PDF tabloları yanlış okunuyor: ad "Led", fiyat 0. | T: `05` | X koordinatına göre sütun ayırma veya desteklenen biçimi dokümante etme. | M |
| İÇE-05 | P1 | İçe aktarma | Okunamayan fiyat sessizce 0 TL kaydediliyor. | T: `05` | Satır hatası olarak raporlansın. | S |
| İÇE-06 | P2 | İçe aktarma | 1.000 satır sınırı sessiz uygulanıyor. | T: `05` | Kullanıcıya uyarı. | S |
| İÇE-08 | P2 | İçe aktarma | Otomatik üretilen kodlar içe aktarmalar arasında çakışıyor. | T: `05` | Benzersiz kod üretimi. | S |

### 2.6 Arayüz

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| UI-01 | P0 | Mobil | 1024 px altında menü kullanılamıyor (arka plan katmanı menünün üstünde). | T: `ui/05-mobile` | z-index sırasını düzeltin. | S |
| UI-02 | P0 | Hızlı Satış | Stok aşımında "Sunucuya ulaşılamadı" gösteriliyor ve taslak fatura kalıyor. | T: `ui/03-workflows` | Stok ön kontrolü + FON-06 + UI-07. | M |
| UI-03 | P0 | Giriş | Yanlış şifrede mesaj yok; form sıfırlanıyor. | T: `ui/01-login` | Login 401'i oturum süresi dolması gibi işlemeyin. | S |
| UI-07 | P0 | Hata mesajı | API'nin 4xx mesajları her yerde "Sunucuya ulaşılamadı" olarak gösteriliyor. | T: `ui/03`; `ApiService.cs`, `UiErrorHelper.cs` | Merkezî hata çözümleme: API'nin mesajını gösterin. | M |
| UI-04 | P1 | Yetki | Yetkisiz kullanıcı `/stock-movements/new` açınca devre çöküyor. | T: `ui/04-roles` | `EditContext` her durumda oluşturulsun. | S |
| UI-06 | P1 | Login | Hata çubuğu login, şifremi unuttum ve hata sayfalarında hep görünüyor. | T: `ui/01-login` | `EmptyLayout`'a gizleme CSS'i ekleyin. | S |
| UI-21 | P1 | Ekran | Depolar arası transfer ve stok sayım ekranı yok. | Kod incelemesi | Transfer + sayım ekranları. | M |
| UI-08…20 | P2 | Çeşitli | Erişilebilirlik, boş 404 sayfası, barkod alanında kod arama, "PDF hazır" yanlış zamanda, yetki mesajları, mobil taşma, görünmez başlık, ikon çakışması, "1,355" biçimi, yanlış başarı toast'ı, toast'ların butonu kapatması, menü sürükle-bırak. | 06 raporu | 06'daki öneriler. | S–M |

### 2.7 Performans ve sınırlar

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| PRF-01 | P1 | Bellek | Blazor testlerden sonra 315–365 MB / 512 MB limit kullanıyor. | ui/07, docker stats | Blazor limitini 1 GB yapın (dev compose'ta zaten 1 GB). | S |
| PRF-02 | P2 | Veri hacmi | 1 M hareket / 10 bin üründe DB 392 MB (+264 MB log); Express 10 GB sınırına kadar ~25 M hareket kapasitesi var. Hiçbir tablo temizlenmiyor/arşivlenmiyor. | 04 §5, §7 | Saklama/arşiv işleri; 8 GB'ta boyut alarmı. | M |
| PRF-03 | P1 | Rapor | Kârlılık raporu büyük veride 12,7 sn sürüyor (tek SQL 12,4 sn): ürün başına ilişkili alt sorgu. | 04 §5; `StockMovementRepository.cs:392-433` | Tek `GROUP BY` + `LEFT JOIN` veya özet tablo. | S |
| PRF-04 | P1 | Rapor | Satış trendi ürün × gün satırlarını sayfalamasız döndürüyor: büyük veride 24 MB yanıt, 1,5 sn. | 04 §5 | Sayfalama, özetleme, yanıt boyutu sınırı. | S |
| PRF-05 | P2 | Dashboard | Büyük veride dashboard 0,7–1,6 sn, hareket listesi 0,75 sn, stok yaşlandırma 2 sn. | 04 §5 | Covering index, keyset sayfalama, günlük özet tablosu. | M |

### 2.8 Ürünleşme ve çok firma

| ID | P | Alan | Bulgu | Kanıt | Öneri | Effort |
|---|---|---|---|---|---|---|
| ÜRN-01 | P0 | Marka | "GLASTOK Demo" manifest/başlık, sabit PDF satıcısı, demo kategorileri ("Elektronik/Gıda/Giyim" migration seed'i). | 08 §1 | Müşteri kimliği tamamen `CompanyProfile`'dan; "Demo" ifadeleri kaldırılsın. | M |
| ÜRN-02 | P0 | Demo veri | `urun-test-135.pdf` herkese açık; demo seeder ve ortak demo şifreleri üretim imajında. | 08 §1.6–1.7 | Üretim derlemesinden çıkarın. | S |
| ÜRN-08 | P0 | Kapsam dışı modül | e-Fatura menüsü ve butonları canlıda görünüyor. | 08 §6.13 | Özellik bayrağıyla gizleyin (modül kapsam dışı). | S |
| ÜRN-03 | P1 | Lisans | AutoMapper 16 lisans anahtarı olmadan kullanılıyor; QuestPDF'nin çok müşterili kullanımı için yazılı teyit gerekiyor. | 08 §5 | Community anahtarı veya Mapperly; QuestPDF teyidi. | S |
| ÜRN-04 | P1 | Yapılandırma | Numara formatı, KDV seti, para birimi, birimler, saat dilimi kodda sabit. | 08 §3 | Firma ayarları ekranı. | L |
| ÜRN-05 | P1 | Kurulum | İlk kurulum sihirbazı yok (firma profili, depo, admin, numaralandırma). | 08 §2 | Kurulum sihirbazı. | M |
| ÜRN-06 | P1 | Altyapı | Compose'ta proje adı, container adları ve volume'ler sabit; ikinci müşteri ilkinin veritabanı volume'üne bağlanabilir. | 08 §9.1 | Müşteri başına compose şablonu + provisioning script'i. | M |
| ÜRN-07 | P2 | Doküman | README / DEPLOY / AGENTS gerçekle uyuşmuyor; kullanıcı kılavuzu yok. | 08 §8 | Tek kaynak kurulum kılavuzu + kullanıcı kılavuzu. | M |

---

## 3) Eşzamanlılık matrisi

| # | Senaryo | Beklenen | Mevcut davranış (ölçülen) | Risk |
|---|---|---|---|---|
| 1 | Aynı ürün+depo, 20 paralel **çıkış** (stok 10) | 10 başarılı, stok 0, defter = stok | ✅ Tam 10 başarılı, 10 "Yetersiz stok" | Düşük |
| 1 | Aynı ürün+depo, 20 paralel **giriş** | 20 başarılı | ❌ 12 başarılı, 8 "eşzamanlı güncelleme hatası"; veri doğru | Orta (EŞZ-04) |
| 1 | Aynı ürün, 20 kasiyer son 5 adedi **satıyor** (Hızlı Satış) | 5 satış, 15 net "yetersiz stok" | ⚠️ 5 satış doğru; 10 istek 500, 7 sahipsiz taslak | Yüksek (EŞZ-01/02, FON-06) |
| 1 | Aynı faturaya 10 paralel **kes** / 10 paralel **iptal** | 1 başarılı, 9 "zaten…" | ⚠️ Stok bir kez düşüyor/iade ediliyor ✅; 9 istek 500 | Orta (EŞZ-02) |
| 2 | Taslak sipariş: **onay** + **iptal** aynı anda | Tutarlı son durum | ✅ Rezervasyon tutarlı (5/5); kaybeden istek bazen 500 | Düşük-Orta |
| 2 | Onaylı sipariş: **iptal** + **faturayı kes** aynı anda | Hem iptal hem kesilmiş olamaz | ✅ İptal kazanıyor, kesme reddediliyor (500 ile); taslak fatura kalıyor | Orta (FON-17) |
| 2 | Aynı siparişe 10 paralel **onay** | Tek rezervasyon | ✅ 1 başarılı, 9 net mesaj | Düşük |
| 2 | Stok 3, 10 taslak aynı anda onaylanıyor | Tam 3 onay | ✅ Rezerve 3 (aşım yok); 5 istek 500 | Orta |
| 3 | Kaynakta stok 5; 4 paralel **transfer** (her biri 3) | 1 başarılı | ✅ 1 başarılı, 3 "Yetersiz stok", kaynak 2 / hedef 3 | Düşük |
| 3 | Rezerveli depodan transfer | Rezerve stok taşınmamalı | ❌ Transfer rezervasyonu tüketti; sipariş faturalanamıyor | **Yüksek (EŞZ-05)** |
| 4 | **Sayım düzeltmesi** + **satış** aynı anda | Geçerli sıralama | ✅ Sonuç geçerli (6); satış isteği 500 | Orta |
| 4 | Sayım rezerve miktarın altında | Kaydedilebilmeli | ❌ "Yetersiz kullanılabilir stok" ile reddediliyor | Yüksek (FON-14) |
| 5 | Pasif ürünün **kodu** ile yeni ürün | Net mesaj | ✅ "Pasif üründe kullanılıyor" (400) | Düşük |
| 5 | Pasif ürünün **barkodu** ile yeni ürün | Net mesaj veya izin | ⚠️ Genel "Veritabanı çakışması" (409) | Düşük |
| 5 | 8 paralel aynı kod/ad: kullanıcı, ürün / kategori, depo | Tek kayıt + 409 | ✅ Kullanıcı ve ürün doğru; kategori ve depo 7×500 | Orta (EŞZ-03) |
| 5 | 20 paralel fatura / sipariş oluşturma | Hepsi benzersiz numarayla | ❌ 8/20 ve 9/20 adet 500 (numara çakışması) | **Yüksek (EŞZ-01)** |
| 6 | İki sekme, aynı ürün formu (eski veriyle kayıt) | 409 / değişiklik korunmalı | ❌ Kayıp güncelleme (fiyat 250 → 100) | Yüksek (FON-15) |
| 6 | İki sekme, aynı refresh token | Oturum düşmemeli | ✅ İkisi de 200 | Düşük |
| 6 | Hızlı Satış çift tıklama | Tek fatura | ✅ Aynı sekmede `saving` bayrağı engelliyor; ağ kopmasında idempotency yok | Orta |
| 7 | Rate limit: 3–5 kullanıcı normal gezinti (Production) | Hata olmamalı | ❌ %19–24 sayfa hatası; rapor sayfalarının %74'ü | **Kritik (GÜV-14)** |
| 7 | Login: aynı IP'den 25 hatalı deneme | Rate limit devreye girmeli | ✅ 5 kez 429; ama `X-Client-IP` ile atlatılabiliyor | Yüksek (GÜV-01) |
| — | Kaos: 60 karışık paralel işlem | Tüm değişmezler korunmalı | ✅ Stok ≥ 0, rezerve ≤ stok, defter = stok, rezerve = açık siparişler | Düşük (veri) |

**Sonuç:** Mekanizma (transaction + rowversion + aggregate) veriyi koruyor. Düzeltilmesi gerekenler hata yönetimi (500 → 409/400 + anlamlı mesaj), numara üretimi, transfer–rezervasyon kuralı ve form düzeyinde iyimser kilit. Ayrıntılı öneriler: [03 §3](03-ESZAMANLILIK-VE-VERI-BUTUNLUGU.md).

---

## 4) Çok firma / white-label boşluk analizi

**Mevcut durum (doğrulandı):**
- Kodda `TenantId` veya `CompanyId` yok; arama sonucu sıfır.
- Tek connection string; `CompanyProfile` tek satır.
- Unique index'ler global (ürün kodu, barkod, kullanıcı adı, belge numaraları).
- Belge numaraları global `MAX+1`.
- Telegram tek bot; önbellek anahtarları global.
- Compose dosyasında sabit proje adı, container adları ve domain'ler.

**Sonuç:** bugün **"bir stack = bir firma"**.

| Kriter | A: Tek DB + `TenantId` | B: Firma başına ayrı DB/stack (önerilen) |
|---|---|---|
| Kod değişikliği | Büyük: 19 entity, global filtreler, unique index'ler, numaralar, önbellek, worker'lar, JWT | Küçük: yapılandırma + kurulum otomasyonu |
| Veri izolasyonu / KVKK | Mantıksal; tek hata = firmalar arası veri sızıntısı | Fiziksel; firma bazlı yedek/geri yükleme kolay |
| Maliyet | Firma başına çok düşük, ama ortak DB Express sınırını (10 GB) hızlı aşar | Firma başına ≈3,3 GB RAM (paylaşılan SQL instance ile düşer) |
| Güncelleme | Tek dağıtım | N stack, otomasyonla yönetilir |
| Effort | L | M |

**Öneri:**
- **İlk 1–10 müşteri:** B seçeneği. Varyant olarak her müşteriye ayrı uygulama konteynerleri, tek SQL Server instance'ında müşteri başına ayrı DB ve ayrı login.
- **A seçeneğine geçiş:** ~10–20+ müşteride ya da self-servis SaaS kararında değerlendirilmeli.

### Yol haritası 1 — "Bugün Ledajans için minimum"
1. Bu dal → `main` (PR #9 dahil); CI'da boş DB'den migration testi.
2. **Temiz canlı ortam:**
   - SQL Server 2022 Express;
   - demo verisi yok;
   - ayrı compose proje adı;
   - yıkıcı anahtarlar kapalı.
3. **Hesaplar ve sırlar:**
   - admin bootstrap'ını düzeltin (OPS-14/15);
   - sırları rotasyona alın (GÜV-11);
   - en az yetkili SQL kullanıcısı tanımlayın (GÜV-12).
4. **Yedekleme:** düzeltilmiş script + dış kopya + geri yükleme tatbikatı + alarm (OPS-01…04).
5. **Hata ve limitler:** rate limiter düzeltmesi (GÜV-14, GÜV-01); hata yönetimi (GÜV-08, EŞZ-02, UI-07).
6. **Kritik iş hataları:**
   - numara üretimi (EŞZ-01);
   - transfer (EŞZ-05);
   - doğrudan faturada sipariş kuralı (FON-03);
   - arama (FON-01);
   - PDF (FON-13/10).
7. **Erişim ve yetki:**
   - pasif kullanıcı ve izin geri alma (GÜV-02);
   - Kıdemli Satış onayı (GÜV-04).
8. **Arayüz P0'ları:** mobil menü, yanlış şifre mesajı, Hızlı Satış.
9. **İçe aktarma P0'ları:** İÇE-01/02. Ürün kataloğu ilk yüklemede bu özellikle aktarılacak.
10. **Ürünleşme P0'ları:** marka/demo temizliği; e-Fatura menüsünü gizleme.

### Yol haritası 2 — "3 ayda çok firmalı satış için minimum" (B modeli)
- **Ay 1:**
  - firma ayarları: numara formatı, KDV seti, para birimi, birimler (ÜRN-04 temeli);
  - marka yapılandırması (ÜRN-01);
  - müşteri başına compose/env şablonu + `provision-customer.sh` (ÜRN-06);
  - imaj registry + semver + `update-all.sh` (OPS-12/21).
- **Ay 2:**
  - müşteri başına yedek ve izleme (OPS-04/20);
  - kurulum sihirbazı + müşteri ve açılış stoğu içe aktarma (ÜRN-05);
  - lisanslar (ÜRN-03);
  - KVKK paketi (GÜV-17);
  - denetim kaydı kapsamı (GÜV-09).
- **Ay 3:**
  - .NET 10 geçişi (OPS-17);
  - gerçek SQL ile entegrasyon testleri ve CI'da E2E (§5);
  - ondalık miktar ve birim (FON-18);
  - dokümantasyon ve sözleşme paketi (ÜRN-07).
  - Gerekirse A modeli için hazırlık: global sabitlerin temizlenmesi ve tenant bağlamı soyutlaması.

---

## 5) Test planı

### 5.1 Manuel duman testi (30 dk) — her deploy sonrası
1. `https://<domain>/health` ve API `/health` → 200.
2. Admin girişi. Yanlış şifrede mesaj çıkıyor mu?
3. Dashboard açılıyor; sayılar mantıklı (düşük stok gürültüsü).
4. Ürün oluştur (barkodlu) → listede ve aramada (Ctrl+K dahil) bul.
5. Stok girişi 10 → ürün stoğu 10.
6. Sipariş oluştur → onayla (rezerve) → faturala → kes → stok düştü mü?
7. Faturanın PDF'ini indir: satıcı/alıcı bilgileri ve tarih doğru mu?
8. Faturayı iptal et → stok iade edildi, sipariş "Onaylandı" mı?
9. Hızlı Satış: barkodla ürün ekle → sat → stok düştü.
10. Stoktan fazla Hızlı Satış → anlamlı mesaj, taslak kalmamalı.
11. Satış ve Depo kullanıcısıyla giriş: menü/butonlar rol şablonuna uygun mu?
12. Mobil (telefon): menüden 3 sayfaya git.
13. Stok raporu + CSV dışa aktarma.
14. Çıkış yap → başka sekmede oturum düşüyor mu?
15. Son yedek dosyası bugün tarihli ve `VERIFYONLY` ile geçerli mi?

### 5.2 Manuel derin test (2–4 saat) — sürüm öncesi
- **İş akışları:**
  - tüm sipariş durum geçişleri (izinli ve yasak);
  - kısmi stokla onay;
  - çok depolu transfer;
  - sayım düzeltmesi (rezervasyonlu ürün);
  - pasif ürün/müşteri davranışı.
- **Eşzamanlılık (2 kişi + 2 sekme):**
  - aynı ürün formu;
  - aynı sipariş (onay vs iptal);
  - aynı son ürünü iki kasiyer satıyor;
  - aynı faturaya çift tıklama.
- **Yetki:** her rol için tüm menüler, doğrudan URL ve API (Postman); pasif kullanıcının etkisinin anında olması.
- **İçe aktarma:**
  - gerçek Ledajans fiyat listesi (Excel + PDF);
  - mükerrer barkod;
  - başlık satırları;
  - ondalıklı fiyatlar;
  - 1.000+ satır.
- **Raporlar:** gece yarısı (TR) civarı kesilen fatura; tutarlar, fatura satırlarıyla karşılaştırma.
- **Operasyon:**
  - yedek al → başka DB'ye geri yükle → sayıları karşılaştır;
  - API restart sonrası admin şifresi ve oturumlar;
  - deploy sırasında açık formlar.
- **Mobil ve tablet:** iOS Safari ve Android Chrome'da Hızlı Satış ve menü.

### 5.3 Otomasyon backlog'u (öncelik sırasıyla 15 test)

| # | Test | Tür | Bu çalışmada |
|---|---|---|---|
| 1 | Boş DB'den tüm migration'lar + önceki sürümden yükseltme (gerçek SQL Server, Testcontainers) | Entegrasyon (C#) | Yok → eklenmeli (KUR-01'i yakalardı) |
| 2 | Genel arama ve rapor sorgularının gerçek SQL'e çevrilebilmesi | Entegrasyon (C#) | Yok → eklenmeli (FON-01'i yakalardı) |
| 3 | Paralel fatura/sipariş oluşturma: numaraların benzersizliği, 500 olmaması | E2E/entegrasyon | ✅ `03-concurrency` CONC-06/07 |
| 4 | Çift tıklama: kes/iptal/onay idempotent, stok tek seferlik | E2E | ✅ CONC-04/05/08/09 |
| 5 | Transfer rezervasyonu korur | E2E | ✅ CONC-11 |
| 6 | Kaos testi değişmezleri (stok, rezerve, defter) | E2E | ✅ CONC-15 |
| 7 | Rol × uç yetki matrisi | E2E | ✅ `04-security` |
| 8 | Pasif kullanıcı / izin geri alma anında etkili | E2E | ✅ `04-security` |
| 9 | Beklenmeyen hata → 5xx (asla 200) | E2E | ✅ `04-security` "girdi sınırları" |
| 10 | Excel içe aktarma: ondalık fiyat, mükerrer barkod, başlık satırı | E2E | ✅ `05-product-import` |
| 11 | Rate limit: iki kullanıcı aynı IP'den bağımsız kota | E2E (Production) | Elle ölçüldü (04 §4) → teste çevrilmeli |
| 12 | Yedek script'i: hata durumunda çıkış kodu ≠ 0, geri yükleme | Script testi | Elle → CI job'u |
| 13 | UI: login (yanlış şifre), mobil menü, Hızlı Satış stok aşımı | Playwright | ✅ `tests/ui` |
| 14 | UI: tüm rotalar duman testi + konsol hatası yok | Playwright | ✅ `tests/ui/02-page-smoke` |
| 15 | PDF içeriği: satıcı/alıcı/tarih (metin çıkarma) | Entegrasyon | Yok → eklenmeli |

**CI önerisi:** `dotnet-ci.yml` şu an sadece birim testlerini çalıştırıyor. Eklenecek iki job:
1. **SQL Server servis konteyneriyle entegrasyon** (madde 1–2);
2. **compose stack + `tests/e2e`**: PR'da `01–02`, gece `03–06`.

Mevcut unit testlerin 128'i sadece kaynak dosyada metin arıyor (davranış testi değil); bunlar zamanla gerçek testlerle değiştirilmeli.

---

## 6) Ledajans go-live kontrol listesi

**Altyapı ve deploy**
- [ ] Ayrı ve temiz sunucu/stack; SQL Server 2022 Express; CU etiketi sabitlenmiş imajlar; demo DB'den veri taşınmaz.
- [ ] Compose proje adı / container / volume adları müşteriye özel; `FORCE_DEMO_*` yok; `ENABLE_AUTO_MIGRATION` yalnızca deploy adımında.
- [ ] Blazor bellek limiti 1 GB; log rotasyonu; `.dockerignore`.
- [ ] Deploy: test edilen SHA → yedek → migration → `/health` kontrolü → gerekirse geri dönüş.

**DNS / TLS**
- [ ] `ledajans` alan adı için A kayıtları (UI; API yalnızca iç ağdan erişilir, public vhost kapalı).
- [ ] Let's Encrypt sertifikası; HSTS.
- [ ] CORS'ta sadece müşteri domain'i.
- [ ] Proxy `X-Client-IP` başlığını ezer.

**Sırlar ve hesaplar**
- [ ] SA / JWT / admin şifreleri yeni ve rastgele; sadece sunucuda `.env` (600 izinli).
- [ ] Uygulama için en az yetkili SQL login'i.
- [ ] İlk admin bir kez oluşturulur; açılışta şifre sıfırlama kapalı; ilk girişte şifre değiştirme.
- [ ] Telegram: yeni bot token'ı (eski token iptal); mesajlarda kişisel veri yok.
- [ ] Kullanıcılar ve roller: Ledajans organizasyon şemasına göre (Kıdemli Satış onay yetkisi düzeltilmiş).

**Veri**
- [ ] Firma profili: unvan, VKN, vergi dairesi, adres, logo, IBAN. PDF'te doğru görünüyor.
- [ ] Depolar, kategoriler (demo kategorileri silinmiş), KDV oranları.
- [ ] Ürün kataloğu içe aktarma: önce test ortamında; 3 ondalıklı fiyat ve mükerrer barkod kontrolü; sonuç örneklem ile karşılaştırılır.
- [ ] Açılış stoğu (depo bazında giriş hareketleri), müşteri listesi.

**Yedek ve izleme**
- [ ] Günlük yedek + sunucu dışı şifreli kopya + 14 gün / 3 ay saklama.
- [ ] İlk geri yükleme tatbikatı yapıldı ve kayıt sayıları eşleşti.
- [ ] Uptime izleme (UI + API `/health`), disk, yedek tazeliği, 5xx alarmları.

**Eğitim ve teslim**
- [ ] Rol bazlı kısa eğitim: satış (sipariş, Hızlı Satış), depo (hareket, sevkiyat), yönetici (kullanıcı, rapor).
- [ ] Kısa kullanıcı kılavuzu + "sorun olursa" iletişim ve destek akışı.
- [ ] KVKK: aydınlatma metni, veri işleme sözleşmesi (yazılımı siz barındırıyorsanız).
- [ ] Sürüm numarası arayüzde görünür; sürüm notu.

---

## 7) Yapılacaklar listesi (öncelik sırasıyla, 25 madde)

| # | İş | Bulgular | P | Effort |
|---|---|---|---|---|
| 1 | PR #9'u `main`'e al; CI'a boş DB'den migration testi | KUR-01 | P0 | S |
| 2 | Yedeklemeyi düzelt: `-b`, compression yok, izinler, dış kopya, geri yükleme tatbikatı, alarm | OPS-01…04 | P0 | M |
| 3 | Canlı ortamı SQL Server 2022 Express'e taşı; temiz kurulum, demo ve yıkıcı anahtarlar kapalı | OPS-07, OPS-16, ÜRN-02 | P0 | M |
| 4 | Deploy hattı: migration adımı, test edilen SHA, sağlık kontrolü; başarısız deploy'ların nedenini çöz | OPS-05, OPS-06 | P0 | M |
| 5 | Admin bootstrap'ı düzelt + sırları rotasyona al + en az yetkili SQL kullanıcısı | OPS-14, OPS-15, GÜV-11, GÜV-12 | P0 | S |
| 6 | Rate limiter'ı auth'tan sonraya al, kullanıcı bazlı partition; `X-Client-IP` güvenini sınırla | GÜV-14, GÜV-01 | P0 | S |
| 7 | Hata yönetimi: middleware 500; çakışma → 409; API mesajı arayüzde gösterilsin | GÜV-08, EŞZ-02, EŞZ-03, UI-07 | P0 | M |
| 8 | Belge numarası için sayaç tablosu | EŞZ-01 | P0 | M |
| 9 | Transfer rezervasyon düzeltmesi | EŞZ-05 | P0 | S |
| 10 | Fatura kuralları: doğrudan faturada `salesOrderId` yasak, KDV listesi | FON-03, FON-05 | P0 | S |
| 11 | Fatura PDF: CompanyProfile satıcısı, alıcı bilgileri, TR tarihi | FON-13, FON-10, ÜRN-01 | P0 | M |
| 12 | Genel aramayı düzelt | FON-01 | P0 | S |
| 13 | Pasif kullanıcı/izin anında etkili (kısa token + güvenlik damgası); UI çıkışında token iptali | GÜV-02, GÜV-03, GÜV-15 | P0 | M |
| 14 | Rol şablonları (Kıdemli Satış onay, Satış iptal kapsamı, CSV izni, depo fiyat görünürlüğü) | GÜV-04…07 | P0 | S |
| 15 | Arayüz P0'ları: mobil menü, yanlış şifre mesajı, hata çubuğu, yetkisiz sayfa çökmesi | UI-01, UI-03, UI-06, UI-04 | P0 | S |
| 16 | Hızlı Satış: stok ön kontrolü + atomik checkout + idempotency | FON-06, UI-02 | P0 | M |
| 17 | İçe aktarma P0'ları: ondalık fiyat, barkod ön kontrolü (+ sessiz 0 fiyat) | İÇE-01, İÇE-02, İÇE-05 | P0 | S |
| 18 | e-Fatura menüsünü gizle; marka ve "Demo" temizliği | ÜRN-08, ÜRN-01 | P0 | S |
| 19 | Form düzeyinde iyimser kilit (RowVersion/ETag) | FON-15 | P1 | M |
| 20 | Sayım kuralı + transfer/sayım ekranları | FON-14, UI-21 | P1 | M |
| 21 | Rapor doğruluğu ve performansı: düşük stok tanımı, TR günleri, satış fiyatı, kâr; kârlılık sorgusu (12,7 sn), satış trendi sayfalama (24 MB) | FON-11, FON-12, PRF-03, PRF-04 | P1 | M |
| 22 | Denetim kaydı kapsamı + asgari KVKK | GÜV-09, GÜV-17 | P1 | M |
| 23 | İçe aktarma ön izleme + başlık/sütun seçimi + PDF sütun ayrımı | İÇE-03, İÇE-04 | P1 | M |
| 24 | CI: gerçek SQL entegrasyon testleri + `tests/e2e` + `tests/ui` job'ları; paket güvenlik taraması | §5.3 | P1 | M |
| 25 | .NET 10 geçişi; ardından çok firmalı otomasyon (yol haritası 2) | OPS-17, ÜRN-03…06 | P1 | L |

### Önerilen ayrı PR'lar
Her biri küçük ve tek amaçlı olmalı; mevcut E2E testleri regresyon olarak kullanılabilir.

1. `fix/migration-fresh-install` (PR #9)
2. `fix/backup-script`
3. `fix/rate-limiter-after-auth`
4. `fix/exception-status-codes`
5. `fix/document-number-counter`
6. `fix/transfer-reservation`
7. `fix/invoice-rules` (`salesOrderId`, KDV)
8. `fix/global-search`
9. `fix/invoice-pdf-identity`
10. `fix/admin-bootstrap`
11. `fix/auth-revocation`
12. `fix/role-templates`
13. `fix/ui-p0` (mobil menü, login mesajı, hata çubuğu, yetkisiz sayfa)
14. `fix/quicksale-checkout`
15. `fix/import-parser`
16. `chore/prod-hardening` (`.dockerignore`, demo temizliği, yıkıcı anahtarlar)

---

## Ekler

### Ek A — Çalıştırılan komutlar (özet)

```bash
# Ortam (yerel Docker; ağ proxy'si + CA konteynerlere geçirildi)
dockerd &                                        # Docker 29.3.1
docker pull mcr.microsoft.com/mssql/server:2022-latest mcr.microsoft.com/dotnet/sdk:8.0 \
            mcr.microsoft.com/dotnet/aspnet:8.0 grafana/k6:0.54.0

# Derleme + birim testleri (repo kökünde; .sln kökte — `GLASTOKDEMO/EstokDemo.sln` yolu yok)
dotnet test EstokDemo.sln -c Release             # Passed! Failed: 0, Passed: 506, Total: 506 (56 s)
dotnet publish EstokDemo.API -c Release; dotnet publish EstokDemo.Blazor -c Release

# Stack: SQL 2022 Express (2 GB), API (768 MB, Performance), Blazor (512 MB, Production)
#  - ilk açılış: migration 20260901141002'de SQL 3701 ile çöktü (KUR-01) → PR #9 merge → 15 sn'de sağlıklı

# API uçtan uca
cd GLASTOKDEMO/tests/e2e && node --test --test-concurrency=1   # 6 dosya, 77 test: 41 geçti / 36 kaldı (47 sn)
#   01-core 13/16 · 02-sales 8/11 · 03-concurrency 3/15 · 04-security 6/12 · 05-import 2/10 · 06-scenarios 9/13

# Arayüz
cd GLASTOKDEMO/tests/ui && npm ci && npm test                   # 70 test: 57 geçti / 13 kaldı

# Yük
k6 run -e STEPS=<10|25|50|100|200> -e STEP_SECONDS=45 tests/k6/capacity-test.js

# Yedek / geri yükleme
bash scripts/backup.sh                           # "Backup successful" ama hata 3201 / 1844, dosya yok
BACKUP DATABASE … WITH CHECKSUM; RESTORE VERIFYONLY; RESTORE DATABASE EstokDemo_DR …   # ✅ 0,2 sn + 0,8 sn
```

### Ek B — Başarısız testler (kısaltılmış log)

Aşağıdaki başarısızlıkların hepsi uygulama hatasıdır (testler doğru davranışı iddia ediyor). Bir hata düzeltilince ilgili test yeşile döner.

| Dosya | Başarısız test | Gözlenen | Bulgu |
|---|---|---|---|
| `01-core-flows` | Ürünü olan kategori / stoğu olan depo silinemez | Stoklu depo silme → 500 | FON-02 |
| `01-core-flows` | Raporlar 200 döner | `/api/search?q=led` → 500 "Arama sırasında bir hata oluştu." | FON-01 |
| `01-core-flows` | Genel arama özel karakterlerde hata vermez | `' OR 1=1 --` → 500 | FON-01 |
| `02-sales-invoice` | İptal sonrası yeniden faturalama bağlantıyı korur | İptal edilen faturanın `salesOrderId` değeri `null` | FON-04 |
| `02-sales-invoice` | `salesOrderId` ile kurallar atlanamamalı | 201; 1 TL'lik fatura siparişi kapattı | FON-03 |
| `02-sales-invoice` | KDV / indirim / fiyat doğrulamaları | KDV %25 → fatura 201, sipariş 201 | FON-05 |
| `03-concurrency` | CONC-02 paralel giriş | 20 girişin 12'si başarılı ("Eşzamanlı güncelleme hatası") | EŞZ-04 |
| `03-concurrency` | CONC-03/05/06/07/08/09/10/14/15 | Yarışlarda 500 dönüyor | EŞZ-01, EŞZ-02 |
| `03-concurrency` | CONC-11 transfer rezervasyonu | Kullanılabilir 2 iken 5 adet transfer → 201 | EŞZ-05 |
| `03-concurrency` | CONC-13 paralel aynı ad | Kategori: 1 × 201, 7 × 500 | EŞZ-03 |
| `04-security` | Rol matrisi | Kıdemli Satış onay 403; Satış iptal 204; CSV 200 | GÜV-04…06 |
| `04-security` | Depo fiyat / pasif kullanıcı / izin geri alma | Tutar görünüyor; yazma 201; yazma 201 | GÜV-07, GÜV-02, GÜV-03 |
| `04-security` | Login kilidi `X-Client-IP` ile | 25 denemenin 0'ı engellendi | GÜV-01 |
| `04-security` | Girdi sınırları | 2 MB gövde → HTTP 200 + `{"statusCode":500}` | GÜV-08 |
| `05-product-import` | 3 ondalık, mükerrer barkod ×2, başlık satırı, 1000 sınırı, PDF ×2, bozuk dosya (8/10) | 0,125 → 125 TL; 409 ile yarıda kesme; başlık ürün oluyor; bozuk dosya 200 | İÇE-01…07 |
| `06-scenarios` | YARIŞ-01, KURAL-01, KURAL-02, KURAL-03 | Yarışta 500; sayım reddi; barkod 409; kayıp güncelleme | EŞZ-02, FON-14, FON-08, FON-15 |
| `tests/ui` | 13 test: login ×3, smoke ×2, iş akışı ×2, rol ×1, mobil ×2, erişilebilirlik ×3 | Bkz. [06](06-ARAYUZ-TESTLERI.md) | UI-01…20 |
