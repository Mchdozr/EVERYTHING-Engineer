# 11 — Büyük (L) İşler

**Tarih:** 10 Ekim 2026 · **Dal:** `claude/pricing-strategy-Q3nNv` (main'e dokunulmadı) · **Kapsam:** [10](10-P1-DUZELTMELERI.md) §6'da onayınızı bekleyen dört büyük iş: OPS-17, FON-18, ÜRN-04 ve GÜV-13'ün çerez tabanlı oturum kısmı. Ayrıca P1 raporunda "çalıştırılmadı" diye kalan API uçtan uca ve Playwright arayüz test paketleri bu turda güncellenip koşuldu; bulduklarının düzeltmeleri de bu rapordadır. e-Fatura kapsam dışı. Sunucu/deploy işleri yapılmadı (§7).

## 1. Özet

| ID | İş | Durum | Commit |
|---|---|---|---|
| OPS-17 | .NET 10 LTS'e geçiş (.NET 8 desteği 10 Kasım 2026'da bitiyor) | ✅ Tamam | `b1194bc` |
| FON-18 | Ondalık miktar ve ölçü birimleri (metre, m², kg…) | ✅ Tamam | `3dc1ce0` |
| ÜRN-04 | İşletme ayarları ekranı: numara biçimi, KDV seti, para birimi, saat dilimi, birimler | ✅ Tamam | `e5dd9b7` |
| GÜV-13 | Çerez tabanlı oturum (BFF): token'lar tarayıcıdan kaldırıldı (CSP kısmı P1 turunda yapıldı) | ✅ Tamam | `5b46687` |

**Test paketlerinin bulduğu ve bu turda düzeltilenler:**

- **UI-01 (P0) düzeltmesi etkisizdi.** P0 raporunda kapandı denen mobil menü sorunu tarayıcıda sürüyordu: telefonda menü linkine dokununca yine yalnızca menü kapanıyordu. Neden CSS seçici gücüydü; P0 turunda bunu yakalayacak tarayıcı testi koşulmamıştı. Bu turda düzeltildi ve tarayıcıda doğrulandı (`09b220b`).
- **İÇE-03/04 kalıntısı.** Tablonun altındaki "Toplam" satırı içe aktarma sonucunda hatalı satır olarak görünüyordu (`0ce3e61`).
- **Test paketleri** P0/P1 davranış değişikliklerine uyarlandı (`b0f7584`, `5b46687`). Düşen testlerin çoğu düzeltmelerden önceki varsayımları içeriyordu (§2).

## 2. Doğrulama

| Ne | Sonuç |
|---|---|
| Birim + entegrasyon testleri | **723 / 723** (P1 sonunda 668; FON-18 sonrası 682, ÜRN-04 sonrası 701, GÜV-13 sonrası 722). Gerçek SQL Server 2022'ye karşı koşuldu (`ESTOK_TEST_SQLSERVER`). |
| Bu turda eklenen testler | Ondalık stok ve belge satırı birimi (SQL Server) · birim hassasiyeti kuralları · işletme ayarlarıyla numaralandırma (LED, yılsız, 7 hane) · geçersiz ayarların reddi · süreç geneli ayarlar · oturum deposu (şifreli dosya, anahtar değişimi, hareketsizlik, dosya izinleri) · tek kullanımlık bilet · aynı oturumda paralel yenilemede tek API çağrısı · kimlik sağlayıcısı · çerez uçları (yönlendirme, çerez bayrakları, çıkış, eski çerez, indirme) · `auth.js` için Node testleri |
| Bağımlılık taraması | `dotnet list package --vulnerable`: hiçbir projede açık yok (P1 sonunda OpenTelemetry.Api orta önemdeydi). CI'da her push/PR'da çalışıyor; yüksek/kritik açıkta kırmızı. |
| Gerçek Dockerfile'lardan derlenen imajlar | Production + otomatik migration + demo verisi: **24 sayfa konsol/CSP hatası 0**. Yeni tabanda (Ubuntu 24.04) QuestPDF fatura PDF'i çalışıyor. |
| Mevcut veritabanında yükseltme (FON-18) | Demo verili veritabanında migration: tüm miktar toplamları birebir aynı (58.819 stok, 1.230 hareket), 136 ürün "Adet". |
| Tarayıcıda (önizleme) | FON-18: birim seçimli ürün formu, 12,5 m giriş, listede "+12.5 m", fatura satırı "2.25 m", PDF'te "2,25 m", stoklu üründe birim kilidi · ÜRN-04: önek/hane/yıl ve %8 KDV kaydı, "Çift" birimi, %8'li Hızlı Satış → LED-000001, %18 reddi (400), sipariş ekranında %0 %1 %8 %10 %20, yeniden başlatmada ayarlar korunuyor |
| GÜV-13 (önizleme + Production imajı) | **19/19** kontrol: oturumsuz sayfa → sunucuda `/login?returnUrl=…`; oturumsuz indirme 401; dönüş adresiyle giriş; çerez `HttpOnly` + `SameSite=Lax` + Production'da `Secure`; `sessionStorage`/`localStorage`'da ve JS'te token yok; yenileme ve gezinme oturumu koruyor; çerezle dosya indirme; ikinci sekme aynı oturumda; çıkışta çerez siliniyor, diğer sekme girişe düşüyor; çıkıştan sonra çerezin kopyası işe yaramıyor; yanlış şifrede mesaj var, çerez yok · Blazor konteyneri yeniden başlatılınca oturum sürüyor (compose'daki gibi adlandırılmış volume'lerle) · 3 dakikalık token'la 200 sn'de 2 sessiz yenileme, uyarı penceresi açılmadı · konsol hatası 0 |
| API uçtan uca (`tests/e2e`, 77 test) | İlk koşu **69/77**. Düşen 8 testin dördü eski varsayımdı ve test güncellendi (aşağıda). PDF içe aktarmadaki iki test gerçek bir kalıntıyı ("Toplam" satırı) gösterdi; düzeltildi. Biri ortam ayarıydı, biri önceden kayıtlı bulgu. Temiz veritabanında ikinci koşu **75/77**. X-Client-IP testi güvenilmeyen IP'den ayrıca koşulunca geçti. Kalan tek hata: İÇE-06 (P2, önceden kayıtlı). |
| Playwright arayüz (`tests/ui`, kapasite testi hariç 73 test) | Production imajlarına karşı **66/73**. Kalan 7'si önceden kayıtlı P2 bulgular: UI-08 (erişilebilirlik, 2 sayfa), UI-09, UI-11, UI-12, UI-13, UI-14. UI-01 testi düzeltmeden önce düşüyordu, sonra geçti. |
| **Çalıştırılmadı** | `tests/ui/07-capacity` (çok sayıda eşzamanlı oturum, yük testi) · CI (yalnızca `main`'e push/PR'da çalışıyor) · boşta bekleme testi kısaltılmış süreyle (20 sn) koşuldu |

**API uçtan uca testlerinde güncellenen varsayımlar ve notlar:**

- **Kaos testi (CONC-15) "hareket defteri ≠ stok" diyordu.** Test, stok hareketi listesini tek sayfada okuyordu; liste ucu sayfa başına en fazla 200 kayıt döndürür. EŞZ-04'ten sonra 60 işlemin hepsi başarılı olduğu için hareket sayısı 51'e çıktı ve en eski kayıt okunmadı. Ürün hatası değil; test artık tüm sayfaları okuyor.
- **Rol şablonları** testteki kopyada P0 öncesi hâlindeydi. Kıdemli Satış onay yetkisi (GÜV-04) ve depo rollerinde fiyat gizliliği (GÜV-07) eklendi.
- **İzni geri alınan kullanıcının eski token'ı** 403 değil **401** alıyor. Güvenlik damgası (GÜV-03) token'ı tümden geçersiz kılıyor; daha güçlü bir davranış.
- **Kayıp güncelleme testi (KURAL-03)** artık arayüz gibi formun sürümünü gönderiyor ve 409 alıyor. Sürüm göndermeyen eski istemciler bilinçli olarak etkilenmiyor (FON-15).
- **X-Client-IP sahteleme testi** bu koşuda IP döndürmek için test makinesine güvenildiğinden düştü. README'de yazdığı gibi güvenilmeyen IP'den koşulunca geçiyor.

## 3. İşler

### 3.1 OPS-17 — .NET 10 LTS

- Tüm projeler `net10.0`. Microsoft paketleri 10.0.12: EF Core, JwtBearer, DataProtection, HealthChecks, Http.Polly, OpenApi ve test paketleri.
- Swashbuckle 6.6.2 → 10.3.0 (ASP.NET Core 10'un OpenAPI 2 kütüphanesiyle uyumlu). OpenTelemetry 1.9 → 1.19 (OpenTelemetry.Api'deki orta önemli açık kapandı).
- Dockerfile'lar `aspnet:10.0` / `sdk:10.0`. Taban imaj artık Ubuntu 24.04; `app` kullanıcısı ve curl kurulumu aynı.
- C# 14'ün 45 nullable uyarısı giderildi. Test paketleri güncellendi; FluentAssertions 6'da bırakıldı (8 sürümü ticari lisans istiyor).
- CI: .NET 10 ve bağımlılık güvenlik taraması.
- README'ler ve AGENTS.md güncellendi.

### 3.2 FON-18 — Ondalık miktar ve ölçü birimleri

- **Miktarlar `decimal(18,3)`:** stok seviyesi, ürün stoğu ve minimum stok, stok hareketi (sayım farkı dahil), sipariş ve fatura satırları; servisler, raporlar, bildirimler (Telegram dahil) ve ekranlar.
- **Birimler tablosu.** 11 birim tanımlı: Adet, Metre, Metrekare, Metreküp, Kilogram, Gram, Litre, Paket, Koli, Takım, Rulo. Her birimin ondalık basamağı var (adet 0, metre 2, kg 3). Ürünlerde birim seçimi; varsayılan Adet.
- **Hassasiyet kuralı domain'de.** Miktar ürünün birimine uymalı (adet: tam sayı). Giriş, çıkış, sayım, rezervasyon, sipariş ve fatura satırında geçerli. İhlalde 400 ve anlaşılır mesaj dönüyor.
- **Birim kilidi.** Stokta veya siparişe ayrılmış miktarı olan ürünün birimi değiştirilemiyor.
- **Belge satırları** kesim anındaki birim sembolünü saklıyor; PDF'te "2,5 m" yazıyor.
- **Ekranlar.** Miktar alanlarının adımı birime göre (adet 1, metre 0,01). Gösterimlerde sondaki sıfırlar yok ve birim sembolü var ("+12.5 m").
- **İçe aktarma.** "Birim" sütunu eklendi (kod, ad veya sembol; boşsa adet).
- **Gizli kesme hataları** bulundu ve düzeltildi: tam sayıya çeviren iki yer (faturada kullanılabilir stok, kârlılıkta satılan miktar).

### 3.3 ÜRN-04 — İşletme ayarları ekranı (Ayarlar > İşletme, yalnızca yönetici)

- **Belge numarası.** Fatura/sipariş öneki, yıl ve sıra hanesi seçilebiliyor; ekranda canlı önizleme var (FTR-2026-00001 / LED-000001).
  - Yıl artık işletme saatine göre alınıyor. Önceden UTC kullanıldığı için Türkiye'de yılbaşının ilk 3 saatinde eski yılın numarası veriliyordu.
- **KDV seti ve varsayılan oran.** Doğrulayıcılar ve tüm ekranlar bu ayarı kullanıyor.
  - Sipariş ekranı hâlâ %8 ve %18 sunuyordu (sunucu reddediyordu); düzeldi.
- **Para birimi** kodu ve sembolü: PDF'te ve tutar biçiminde kullanılıyor.
- **Saat dilimi:** rapor gün sınırları, PDF ve ekrandaki tarihler, stokta kalma günü. Önceden sabit +3 saatti.
- **Birim yönetimi:** ekleme, düzenleme, pasifleştirme.
  - Kullanımdaki birimin ondalık basamağı azaltılamaz.
  - Adet pasifleştirilemez.
- **Yetki ve kayıt.** Değişiklikleri yalnızca yönetici yapabilir ve hepsi denetim kaydına yazılır.
  - API ayarları açılışta uygular. Arayüz girişte uygular ve en geç 5 dakikada yeniler.
  - Kurulum sihirbazındaki numara biçimi adımı bu ekrana bağlandı.
- **Varsayılanlar önceki davranışla aynıdır;** ayar girilmezse hiçbir şey değişmez.

### 3.4 GÜV-13 — Çerez tabanlı oturum (BFF)

**Önceki durum:** access ve refresh token tarayıcının `sessionStorage`'ındaydı. Bir XSS bunları okuyup başka yerden kullanabilirdi; refresh token 30 gün geçerliydi. P1 turundaki CSP bu riski azaltmış ama kaldırmamıştı.

**Yeni durum:**

- **Token'lar sunucuda.** Token'lar Blazor sunucusundaki oturumda tutuluyor. Tarayıcıda yalnızca şifreli bir oturum çerezi var: `HttpOnly`, `SameSite=Lax`, Production'da `Secure`. JavaScript token'a erişemiyor. Eski sürümden kalan `sessionStorage` anahtarları ilk açılışta siliniyor.
- **Giriş.** Şifre her zamanki gibi sunucu tarafında doğrulanıyor. Ardından tarayıcı çerezi tek kullanımlık, 2 dakikalık bir biletle alıyor. Başka siteden gelen istek ve giriş CSRF'i reddediliyor.
- **Sayfalar sunucuda korunuyor.** Oturumsuz istek, uygulama başlamadan `/login?returnUrl=…` adresine yönleniyor. Giriş, şifremi unuttum, hata ve "bulunamadı" sayfaları herkese açık. Rol ve izin kontrolleri sayfa içinde, eskisi gibi.
- **İndirmeler.** Rapor, fatura PDF'i ve KVKK dosyası çerezle yetkilendiriliyor; API'ye oturumun token'ı gidiyor. Oturumsuz indirme 401 alıyor; giriş sayfası dosya diye kaydedilmiyor.
- **Sessiz yenileme sunucuda.** API refresh token'ı her yenilemede değiştiriyor; eskisi tekrar kullanılırsa kullanıcının tüm oturumlarını kapatıyor. Bu yüzden aynı oturumu kullanan sekmeler aynı anda yenilese de API'ye tek istek gidiyor. Süresi dolmak üzere olan token istekten önce yenileniyor. API oturumu reddederse kullanıcı girişe dönüyor.
- **Çıkış.** Bu oturumun refresh token'ı API'de iptal ediliyor ve çerez siliniyor. Aynı tarayıcıdaki diğer sekmeler de girişe düşüyor; çıkıştan sonra çerezin kopyası işe yaramıyor.
- **Yeniden başlatma.** Oturumlar şifreli dosyalarda (izin 600) ve yeni `blazor_sessions` volume'ünde. Blazor yeniden başlayınca veya deploy olunca kullanıcılar çıkış yapmıyor.
- **Süre.** Oturum 8 saat hareketsiz kalırsa düşüyor. "Beni hatırla" seçilirse çerez tarayıcı kapanınca silinmiyor.
- **Paylaşılan HTTP istemcileri.** Blazor'ın API istemcilerinde çerez saklama kapatıldı. Önceden API'nin giriş yanıtındaki çerezler, aynı bağlantı havuzunu kullanan başka kullanıcının isteğine ekleniyordu. API bu çerezleri kimlik için okumadığından bir açık oluşmamıştı.
- **Oturum uyarısı.** Token ömrünün yarısı dolmadan yenileme yapmıyor. Kısa ömürlü token ayarında her 15 saniyede bir yenileme yapılıp giriş hız sınırına takılınıyordu.
- **Kaldırılan kod.** Tarayıcıdan token okuyan kimlik sağlayıcısı, token deposu ve önyükleme yönlendirmesi (`auth-boot.js`).

## 4. Ek düzeltmeler

| Konu | Ne değişti | Commit |
|---|---|---|
| UI-01 (P0) — düzeltmenin düzeltmesi | Masaüstü menü kuralı ID seçicili olduğu için mobil kuralını eziyordu: çekmece z-index 30'da, arka plan katmanı 1040'ta kaldı. Mobilde aynı güçte seçiciyle düzeltildi; CSS önbellek sürümü değişti. Önceki sözleşme testi yalnızca değerin dosyada geçtiğine bakıyordu; artık seçici gücünü de denetliyor. Tarayıcıda: çekmece 1041, dokunuş bağlantıya ulaşıyor, `/products` açılıyor. | `09b220b` |
| İçe aktarmada "Toplam" satırı | "Toplam", "Ara Toplam", "Genel Toplam:" gibi bir etiket ve ardından yalnızca tutar içeren satır atlanıyor. Adında "Toplam" geçen ürünler etkilenmiyor. | `0ce3e61` |
| Test paketleri | `tests/e2e`: §2'deki güncellemeler. `tests/ui`: oturum çerezle açılıyor (çalıştırma başına tek arayüz girişi); giriş ve oturum senaryoları çerez modeline göre; `/not-found` artık oturumsuz da açılıyor (eskiden girişe atılıyordu); iş akışı testinin yedek ürünü sabit kategori Id'si yerine ilk kategoriyi kullanıyor. | `b0f7584`, `5b46687` |

## 5. Deploy öncesi bilinmesi gereken davranış değişiklikleri

1. **İki yeni migration:** `DecimalQuantitiesAndUnits`, `AddBusinessSettings`. Projede toplam 24 migration var.
   - Miktar kolonları `int`'ten `decimal(18,3)`'e genişler; mevcut değerler aynı kalır. İndeksler yeniden kurulur, büyük tablolarda birkaç dakika sürebilir.
   - Önerilen sıra: doğrulanmış yedek → `scripts/migrate.sh` → yeni sürüm. CD hâlâ migration çalıştırmıyor (OPS-05).
2. **.NET 10.**
   - İmajlar derlenirken .NET 10 SDK imajı kullanılır; sunucuda ayrıca .NET kurulumu gerekmez.
   - Geliştirme ortamları için .NET 10 SDK gerekir. Cursor'daki kurulum (update) script'i depoda değil; .NET 10 SDK'yı kuracak şekilde güncellenmeli.
3. **Oturum (GÜV-13): deploy sonrası herkes bir kez yeniden giriş yapar.** Eski sürümün `sessionStorage` oturumları geçersizdir; açık sekmeler girişe düşer.
   - **HTTPS şarttır** (çerez `Secure`). Yalnızca HTTPS'siz iç ağ kurulumunda `Bff__SecureCookie=false` verilebilir.
   - Yeni volume `blazor_sessions` compose ile otomatik oluşur. `blazor_dp_keys` korunmalıdır; silinirse tüm oturumlar düşer, veri kaybı olmaz.
   - Tek Blazor kopyası varsayılır. Ayrıntı: `DEPLOY.md` §14.
4. **Miktarlar ondalık.**
   - Adet birimli ürünlerde küsuratlı miktar 400 ile reddedilir.
   - Mevcut tüm ürünler "Adet" olur. Metre/kg ile satılacak ürünlerin birimi stok girişinden önce değiştirilmelidir; stoklu üründe birim kilitlidir.
5. **İşletme ayarları.**
   - Varsayılanlar eskisiyle aynı (FTR-yyyy-nnnnn, %0/1/10/20, TRY, UTC+3).
   - Sipariş ekranındaki %8 ve %18 seçenekleri kalktı (sunucu zaten reddediyordu).
   - Ayar değişikliği arayüzde en geç 5 dakikada uygulanır.
6. **CSS önbellek sürümü değişti** (UI-01). Tarayıcılar yeni stili kendiliğinden alır.
7. **Yeni yapılandırma anahtarları:** `Bff__SecureCookie`, `Bff__IdleTimeout`, `Bff__SessionDirectory`, `Bff__CookieName`. Varsayılanları güvenli tarafta.

## 6. Açık kalanlar

- **Önceden kayıtlı P2 bulgular** (test paketlerinde hâlâ görünüyor):
  - UI-08: erişilebilirlik etiketleri.
  - UI-09: bilinmeyen adres boş sayfa.
  - UI-11: kaydet penceresi iptal edilse de "PDF hazır." mesajı.
  - UI-12: e-Fatura modülü kapalıyken veya yetki yokken "Beklenmeyen bir hata oluştu".
  - UI-13: Siparişler açılırken bir an "yetkiniz yok".
  - UI-14: mobil dashboard'da 20 px taşma (veriye bağlı).
  - İÇE-06: 1.000 satır sınırı sessiz uygulanıyor.
- **Kapasite testi** (`tests/ui/07-capacity`) bu turda koşulmadı. Oturum artık sunucuda tutulduğu için çok sayıda eşzamanlı kullanıcıda Blazor belleği yeniden ölçülmeli. Ek yük oturum başına birkaç KB.
- **CI.** `tests/e2e` ve `tests/ui` CI'a eklenmedi (kararınız: şimdilik gerek yok). Paketler güncel ve yerelde çalışıyor.

## 7. Sunucu / deploy işleri (sonra yapılacak)

| # | İş | Bulgu |
|---|---|---|
| 1 | Bu dalın deploy'u: yedek → `migrate.sh` (2 yeni migration) → yeni imajlar; HTTPS ve `blazor_dp_keys` volume'ünün korunduğunun kontrolü; kullanıcılara "bir kez yeniden giriş" duyurusu | OPS-17, FON-18, ÜRN-04, GÜV-13 |
| 2 | CD: imajı registry'de (GHCR) derleme, test edilen SHA'yı deploy etme, `/health` kapısı, otomatik geri dönüş | OPS-12 |
| 3 | Dış izleme ve `health-alert.sh` için cron, Telegram operasyon sohbeti | OPS-20 |
| 4 | Sunucuda `estok_app` kullanıcısı, API'nin bu kullanıcıya geçmesi; migration'ların `migrate.sh` ile çalışması | GÜV-12 |
| 5 | Demo sunucusunda Blazor bellek limiti | PRF-01 |
| 6 | AutoMapper lisans anahtarı ve QuestPDF lisans koşullarının teyidi | ÜRN-03 |
| 7 | Aydınlatma metninin hukukçu kontrolü, VERBİS, veri işleme sözleşmeleri; sunucuda `DataRetention` değerleri | GÜV-17 |
| 8 | İlk gerçek müşterinin `provision-customer.sh` ile ayrı kurulumu | ÜRN-06 |
| 9 | Demo kurulumunda API'ye SA şifresi hâlâ `.env` ile gidiyor; ayrı `api.env`'ye geçirilmeli | ÜRN-06, GÜV-12 |
| 10 | Cursor ortamının kurulum script'inde .NET 10 SDK | OPS-17 |
| 11 | P0'dan kalanlar: canlı DB → SQL Server 2022 (OPS-07), başarısız deploy incelemesi (OPS-06), CD'ye migration adımı (OPS-05), sunucu dışı yedek (OPS-04), şifre/token rotasyonu (GÜV-11), bu dalın / PR #9'un `main`'e alınması | [09](09-P0-DUZELTMELERI.md) §5 |
