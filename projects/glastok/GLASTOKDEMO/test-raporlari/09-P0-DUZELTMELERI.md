# 09 — P0 Düzeltmeleri (kod)

**Tarih:** 9 Ekim 2026 · **Dal:** `claude/pricing-strategy-Q3nNv` (main'e dokunulmadı) · **Kapsam:** [00](00-DENETIM-RAPORU.md)'daki P0 bulgulardan **kod değişikliğiyle** kapatılabilenler. e-Fatura kapsam dışı. Sunucu/deploy işleri bu turda yapılmadı (§5).

## 1. Özet

| Durum | P0 sayısı | Bulgular |
|---|---|---|
| ✅ Kodla kapatıldı | 27 | OPS-01, OPS-02, OPS-03, OPS-14, OPS-15, OPS-16 · FON-01, FON-03, FON-10, FON-13 · EŞZ-01, EŞZ-02, EŞZ-05 · GÜV-01, GÜV-02, GÜV-04, GÜV-08, GÜV-14 · İÇE-01, İÇE-02 · UI-01, UI-02, UI-03, UI-07 · ÜRN-01, ÜRN-02, ÜRN-08 |
| 🟡 Kod kısmı bitti, sunucu işi kaldı | 3 | KUR-01 (CI testi var; PR #9 main'e alınmalı) · GÜV-11 (kurulum script'i rastgele sır üretiyor; mevcut sırlar ve Telegram token'ı döndürülmeli) · OPS-04 (geri yükleme script'i ve dış kopya/alarm kancaları var; dış depo, cron ve tatbikat kurulmalı) |
| ⬜ Kod dışı (sunucu / süreç) | 3 | OPS-05 (CD'ye migration adımı) · OPS-06 (başarısız deploy'ların incelenmesi) · OPS-07 (canlı DB → SQL Server 2022) |

Aynı paketlerde kalan **12 P1** de kapatıldı: EŞZ-03, FON-05, FON-06 (atomik kısım), GÜV-03, GÜV-05, GÜV-06, GÜV-07, GÜV-15, İÇE-05, İÇE-07, UI-04, UI-06.

## 2. Doğrulama

| Ne | Sonuç |
|---|---|
| Birim testleri | **605 / 605** geçti (denetimde 506; 99 yeni regresyon testi) |
| SQL Server 2022 entegrasyon testi (`DocumentNumberSqlServerTests`) | Boş veritabanına tüm migration'lar uygulandı; 20 paralel istek benzersiz ve ardışık fatura numarası aldı; rollback numarayı geri verdi |
| `RemoveUnusedSeedCategories` migration'ı (SQL Server'da elle) | Boş kurulumda tohum kategori kalmadı; ürün bağlı ve yeniden adlandırılmış kategoriler korundu; geri alma hatasız |
| `backup.sh` / `restore.sh` (SQL Server 2022'de) | Yedek + `RESTORE VERIFYONLY` geçti; hatalı DB adında çıkış 1, eski yedekler silinmedi; tatbikatta 6 tablonun kayıt sayısı eşit; canlı geri yükleme sonrası DB `MULTI_USER / ONLINE` |
| API duman testi 1 (geçici API, temiz DB, `Production`; 16 migration uygulandı) — **17/17** | Token'da güvenlik damgası, ömür 15 dk · pasifleştirilen kullanıcının token'ı **anında 401** · yalnızca e-posta düzenlemesi oturumu düşürmüyor · yanlış şifre 401 + mesaj · genel arama 200 · 2 MB gövde 413 · paralel aynı kategori: 1×201, 500 yok · refresh ve çıkış sonrası refresh 401 |
| API duman testi 2 — **13/13** | Hızlı Satış stok aşımında "Yetersiz stok: Led Panel … (kullanılabilir: 5, istenen: 8)" ile 400; **taslak ve numara kalmadı** · geçerli satışta stok 5→2 · `salesOrderId`'li doğrudan fatura 400 · 10 paralel faturada ardışık numara · ürün koduyla genel arama |
| **Çalıştırılmadı** | 77 API uçtan uca + 70 Playwright arayüz testi (yerel test yığınının yeniden kurulmasını gerektiriyor) · CI'daki SQL Server işi (CI yalnızca `main`'e push/PR'da çalışıyor) |

## 3. Düzeltmeler

| ID | Ne değişti | Commit |
|---|---|---|
| EŞZ-05 | Transfer kaynak depodan yalnızca serbest stoktan çıkış yapıyor (`consumeReservation: false`). | `bb0c95c` |
| GÜV-08 | Beklenmeyen istisna **500**; `BadHttpRequestException` kendi koduyla (413/400). | `9f0cdd7` |
| İÇE-01/02/05/07 | Excel sayı hücreleri `decimal` okunuyor (0,125 artık 125 değil; kuruşa yuvarlanıyor). Barkod tekilliği önceden kontrol ediliyor; dosya içi ve DB çakışması **satır hatası**, içe aktarma yarıda kalmıyor. Boş/okunamayan/negatif fiyat satır hatası. Bozuk dosya 400. | `33fac92` |
| FON-03, FON-10 | Doğrudan faturada `salesOrderId` 400. PDF tarihleri TR saatiyle. | `4ae628b` |
| FON-01 | Genel arama ürün listesinin parametreli SQL aramasını kullanıyor (500 yok). | `74d9c1e` |
| GÜV-04/06/07 | Kıdemli Satış sipariş onaylıyor. CSV için `CanExportReports` şart (buton da gizli). Depo rolleri tutar görmüyor (DTO varsayılanı `false`, API'de rol kuralı). | `540a544` |
| GÜV-14, GÜV-01 | Rate limiter kimlik doğrulamadan sonra, **kullanıcı başına** bölüm; rapor kotası 60/dk. `X-Client-IP` yalnızca `ClientIp:TrustedProxies` ve çözülen `ClientIp:TrustedProxyHosts` (varsayılan `blazor`) adreslerinden kabul ediliyor. | `b3fa1ce` |
| OPS-14, OPS-15 | Admin şifresi açılışta sıfırlanmıyor (tek seferlik `ADMIN_PASSWORD_RESET=true`). Migration'daki bilinen hash'li seed admin ilk açılışta `ADMIN_PASSWORD` ile değişiyor; yoksa API açılmıyor. | `0a5c114` |
| OPS-16, ÜRN-02 | `FORCE_DEMO_*` yalnızca Development veya `DEMO_INSTANCE=true` ile; aksi halde API açılmıyor. Prod compose'dan çıkarıldı (demo overlay'inde). `plesk-recover.sh` / `plesk-reseed-demo.sh` onay istiyor. Test PDF'i `wwwroot`'tan çıktı. | `0f066ec` |
| OPS-01/02/03, GÜV-11 | `backup.sh`: `sqlcmd -b`, COMPRESSION yok, `CHECKSUM` + `VERIFYONLY`, hata → çıkış 1, eski yedekler korunur, şifre komut satırında görünmez, isteğe bağlı `rclone` ve Telegram uyarısı. Yeni `restore.sh` (tatbikat + onaylı canlı geri yükleme). Klasör uid 10001. `setup-server.sh` rastgele sır üretiyor. | `dfac39b` |
| UI-01, UI-03, UI-06, UI-04 | Mobil menü katmanın üstünde. Login 401'i çıkış akışına girmiyor (mesaj görünüyor, girişte ~750 ms bekleme de kalktı). Hata çubuğu giriş sayfalarında gizli. Yetkisiz stok hareketi formu çökmüyor. | `55b7d78` |
| ÜRN-08, ÜRN-01 | `Features:EInvoice` (varsayılan kapalı) e-Fatura menüsünü, sayfasını, butonlarını, ayarlarını ve izinlerini gizliyor. "Demo" adı manifest'ten kalktı. Kullanılmayan Elektronik/Gıda/Giyim tohum kategorileri migration ile siliniyor. | `3cf89cf` |
| FON-13 | PDF satıcısı Ayarlar > Firma'dan; alıcı unvan, VKN/TCKN, vergi dairesi, adres, telefonla. "Elektronik ortamda oluşturulmuştur" yerine "e-Fatura/e-Arşiv yerine geçmez" notu. | `60fa373` |
| EŞZ-02, EŞZ-03 | Controller'lar `DbUpdateException`'ı yutmuyor; middleware 409 + anlamlı mesaj (benzersizlik, ilişki, kilitlenme, eşzamanlı değişiklik). | `a3d6291` |
| UI-07 | `ApiErrors.EnsureSuccessAsync`: API'nin mesajı (middleware, ModelState, ProblemDetails, düz metin) arayüze taşınıyor; yalnızca gerçek bağlantı hataları ve 502/503/504 "Sunucuya ulaşılamadı". | `ad1a616` |
| EŞZ-01 | Belge numarası `DocumentCounters` satırından, belgeyi ekleyen transaction içinde: çakışmasız, rollback'te boşluksuz, çok kopyada güvenli. | `82b6db9` |
| KUR-01 (kod) | CI'a SQL Server 2022 servisi; boş DB'den migration + numara eşzamanlılık testi. | `252f540` |
| GÜV-02, GÜV-03, GÜV-15 | Güvenlik damgası: pasifleştirme, rol/izin/şifre değişikliğinde eski token anında geçersiz. Access token 15 dk; arayüz süre dolmadan sessizce yeniliyor. Arayüz çıkışı bu cihazın refresh token'ını iptal ediyor. | `b73461e` |
| UI-02, FON-06 | `POST /api/invoices/quick-sale`: oluştur + stok kontrolü + numara + kes tek transaction'da; Hızlı Satış bu ucu kullanıyor. | `98dca0b` |
| FON-05 | KDV yalnızca %0/%1/%10/%20. | `f7757c1` |
| GÜV-05 | Satış rolü yalnızca kendi taslak siparişini iptal edebiliyor (403). | `fc84cb3` |

## 4. Deploy öncesi bilinmesi gereken davranış değişiklikleri

1. **Üç yeni migration var** (`RemoveUnusedSeedCategories`, `AddDocumentCounters`, `AddUserSecurityStamp`). CD şu an migration çalıştırmıyor (OPS-05). Bu dal migration'sız açılırsa **giriş çalışmaz** (`SecurityStamp` kolonu yok). Deploy'da önce yedek, sonra `ENABLE_AUTO_MIGRATION=true` (veya migration adımı).
2. **Admin:** Veritabanında seed admin'in bilinen hash'i duruyorsa ilk açılışta `ADMIN_PASSWORD` zorunlu. Sonraki açılışlarda şifreye dokunulmaz; unutulursa tek seferlik `ADMIN_PASSWORD_RESET=true`.
3. **Oturum:** Access token 15 dk. Deploy sonrası her kullanıcı bir kez sessiz yenileme yapar (eski token'larda damga yok). Yetki/rol değişikliği ve pasifleştirme kullanıcıyı hemen çıkarır.
4. **Demo verisi:** `FORCE_DEMO_SEED/RESEED` yalnızca `DEMO_INSTANCE=true` ile (Plesk demo overlay'inde tanımlı). Müşteri kurulumunda bu anahtarlar `.env`'de kalırsa API açılmaz; bilinçli bir koruma.
5. **İstemci IP'si:** `X-Client-IP` yalnızca compose'daki `blazor` servisinden kabul edilir. Farklı topolojide `ClientIp__TrustedProxies__0=<ip>` verilmeli. Sunucudaki nginx'e `proxy_set_header X-Client-IP $remote_addr;` eklenmesi önerilir (`scripts/plesk-nginx-demo.conf`).
6. **Rate limit** kullanıcı başına (rapor 60/dk, arama 30/dk, genel 240/dk). Metriklerde 429'lar artık görünür.
7. **e-Fatura** arayüzde gizli. Göstermek için Blazor'a `Features__EInvoice=true`.
8. **Fatura PDF'i** satıcı bilgisini Ayarlar > Firma'dan alır. Firma profili doldurulmadan PDF'te uyarı çıkar.
9. **`backup.sh`** Azure SQL Edge'de çalışmaz (imajda `sqlcmd` yok) ve bunu açıkça hata olarak bildirir. OPS-07 (SQL Server 2022'ye geçiş) sonrası çalışır.
10. **KDV** yalnızca %0/%1/%10/%20. **Satış** rolü yalnızca kendi taslak siparişini iptal eder. Hızlı Satış tek uç: `/api/invoices/quick-sale`.
11. Kullanılmayan **Elektronik / Gıda / Giyim** kategorileri silinir (ürün bağlıysa veya adı değiştirildiyse korunur).
12. **E2E test paketi:** `X-Client-IP` rotasyonu artık işe yaramaz; `tests/e2e/README.md`'deki `ClientIp__TrustedProxies__0` ayarı kullanılmalı.

## 5. Kalan P0'lar (kod dışı — sonra yapılacak)

| # | İş | Bulgu |
|---|---|---|
| 1 | Canlı veritabanını SQL Server 2022 Express'e taşımak (temiz kurulum, pin'li imaj, `MSSQL_MEMORY_LIMIT_MB`) | OPS-07 |
| 2 | Sunucudaki başarısız deploy'ların (1–2 Eylül) incelenmesi; kirli çalışma kopyası, test edilen SHA'nın deploy edilmesi | OPS-06 |
| 3 | CD hattına migration adımı: yedek → migration → başlatma → `/health` kontrolü | OPS-05 |
| 4 | Sunucu dışı yedek: `rclone` remote'u (şifreli), cron, hata uyarısı (`BACKUP_RCLONE_REMOTE`, `BACKUP_ALERT_TELEGRAM_CHAT_ID`), aylık `restore.sh` tatbikatı | OPS-04 |
| 5 | Şifre / token rotasyonu: SA, JWT, admin şifreleri; Telegram bot token'ı BotFather'dan iptal; gerekirse git geçmişinin temizlenmesi | GÜV-11 |
| 6 | PR #9'un (ve bu dalın) `main`'e alınması; CI'daki yeni SQL Server işinin yeşil olduğunun görülmesi | KUR-01 |
| 7 | Sunucu ayarları: nginx'te `X-Client-IP` ezme satırı; demo sunucusunda `.env`'de `FORCE_DEMO_*` varsa overlay'deki `DEMO_INSTANCE` ile uyum; Ayarlar > Firma bilgilerinin girilmesi | GÜV-01, OPS-16, FON-13 |

## 6. Açık kalan önemli P1'ler (seçili)

- **FON-06 idempotency anahtarı:** Hızlı Satış atomik oldu; ağ kopması sonrası tekrar gönderime karşı `Idempotency-Key` henüz yok (butonun işlem sırasında kilitli olması çift tıklamayı önlüyor).
- **EŞZ-04:** Aynı stok satırına yoğun yazmada %40'a varan "eşzamanlı güncelleme" reddi (koşullu atomik UPDATE veya satır kilidi).
- **GÜV-09** denetim kaydına sipariş/fatura/stok hareketleri; **GÜV-12** en az yetkili SQL kullanıcısı; **GÜV-13** Blazor CSP.
- **İÇE-03/04:** içe aktarmada başlık satırı seçimi ve düz metin PDF sütunları.
- **Fatura kimliği anlık görüntüsü:** PDF şu an satıcı/alıcı bilgisini güncel kayıttan basıyor; kesim anındaki kopyanın saklanması (müşteri adresi değişince eski faturalar değişmesin).
