# 05 — Güvenlik ve Yetkilendirme

Testler: `tests/e2e/04-security.test.mjs` (12 test). Ayrıca kaynak kodda ve repo geçmişinde statik inceleme yapıldı.

**Özet:**
- **Sağlam olanlar:** Kimlik doğrulama çekirdeği (JWT imzası, süre ve audience kontrolü, refresh token rotasyonu ve yeniden kullanım tespiti), hata yanıtlarının iç ayrıntı sızdırmaması ve API'nin güvenlik başlıkları.
- **Zayıf olanlar:**
  - **Yetkinin geri alınması:** Pasif kullanıcı ve geri alınan izin, token süresi dolana kadar çalışmaya devam ediyor.
  - **Login rate limit:** Atlatılabiliyor.
  - **Rol şablonları:** İş kurallarıyla çelişiyor.
  - **Hata kodları:** Beklenmeyen hatalar HTTP 200 dönüyor.

## 1. Bulgular

| ID | P | Bulgu | Kanıt |
|---|---|---|---|
| GÜV-01 | **P0** | Login rate limit'i (IP başına 5 dakikada 20) ve IP bazlı kilit, `X-Client-IP` başlığı değiştirilerek tamamen atlatılabiliyor. Bu, parola püskürtme (password spraying) saldırısına kapı açıyor. | Aynı IP'den 25 denemenin 5'i 429 aldı; başlık her istekte değiştirilince 25 denemenin **hiçbiri** engellenmedi. Kullanıcı adı başına 20 denemelik kilit çalışmaya devam ediyor. |
| GÜV-02 | **P0** | Pasifleştirilen kullanıcı, elindeki access token ile okuma **ve yazma** yapmaya devam ediyor. Süre canlıda 120 dakikaya kadar. | Pasifleştirme sonrası stok hareketi **201**, okuma 200, refresh 401. |
| GÜV-03 | P1 | Geri alınan izin token süresi dolana kadar kullanılabiliyor (izinler JWT içinde taşınıyor). | `CanCreateStockMovements` kaldırıldıktan sonra eski token ile stok hareketi **201**. |
| GÜV-04 | **P0** | "Kıdemli Satış" rolü siparişi **onaylayamıyor**. Şablondaki açıklama "onay SeniorSales/Admin'de kalır" diyor (`EstokDemo.Shared/UserPermissionsTemplates.cs:67-72`), ama `SeniorSalesTeam()` `CanConfirmSalesOrders` vermiyor. Sipariş onayını yalnızca Kıdemli Depo ve Admin yapabiliyor. | Matris: Sipariş onayla / SeniorSales → 403. |
| GÜV-05 | P1 | "Satış" rolü **başkasının onaylı siparişini** iptal edebiliyor. Şablon notu bu yetkiyi "kendi taslak siparişini iptal" için verdiğini söylüyor, ama sunucuda sahiplik ve durum kontrolü yok. | Matris: Onaylı siparişi iptal / Sales → 204. |
| GÜV-06 | P1 | CSV dışa aktarma `CanExportReports` iznine bakmıyor, sadece `CanViewReports` kontrol ediliyor (`ReportsController.cs:103`). | Sales ve Warehouse → 200 (beklenen 403). |
| GÜV-07 | P1 | UI'dan oluşturulan **Depo** kullanıcıları sipariş tutarlarını görüyor. DTO'da `CanViewSalesOrderPricing` varsayılanı `true` ve şablon bunu ezmiyor; Core rol varsayılanı ise `false`. | Depo kullanıcısıyla `GET /api/salesorders/{id}` sonucunda `grandTotal` görünüyor. |
| GÜV-08 | **P0** | Global hata yakalayıcının `default` dalı HTTP durum kodunu atamıyor (`EstokDemo.API/Middleware/GlobalExceptionHandlerMiddleware.cs:126-130`). Beklenmeyen her istisna **HTTP 200** + `{"statusCode":500,...}` olarak dönüyor. Blazor istemcisi `EnsureSuccessStatusCode()` ile bunu başarı sayıyor. | 1 MB'ı aşan gövde, bozuk .xlsx/.pdf yüklemesi → 200. |
| GÜV-09 | P1 | Denetim kaydı (aktivite logu) sipariş, fatura ve stok hareketlerini kaydetmiyor. Sadece giriş/çıkış, kullanıcı, ürün, kategori, depo ve müşteri işlemleri var. | 174 kayıtlık örnekte sipariş/fatura/hareket türü yok. |
| GÜV-10 | P2 | Blazor yanıtlarında `X-Content-Type-Options`, `Referrer-Policy` ve `Content-Security-Policy` yok. API'de hepsi var. | Başlık testi. |
| GÜV-11 | **P0** | Repoda gerçek görünen sırlar var. | `scripts/setup-server.sh` (SA/JWT/admin şifreleri); git geçmişinde Telegram bot token'ı; `launchSettings.json` içinde zayıf geliştirme şifresi. Değerler rapora alınmadı. |
| GÜV-12 | P1 | Uygulama veritabanına `sa` hesabıyla bağlanıyor (tüm compose dosyaları). `scripts/init-db-user.sql` (en az yetkili kullanıcı) hiç kullanılmıyor. | Compose dosyaları. |
| GÜV-13 | P1 | Token'lar `sessionStorage`'da, UI'da CSP yok, refresh token 30 gün geçerli ve UI çıkışında iptal edilmiyor. XSS durumunda uzun süreli oturum çalınması riski var. `[Authorize]` HTTP seviyesinde kullanılamadığı için (`Pages/_Imports.razor` notu) sayfa düzeyinde politika tabanlı yetki yok. | Çıkış sonrası okuma 200; UI testi (refresh 200) |

## 2. Rol / izin matrisi (ölçülen)

Kullanıcılar UI'nın kullandığı şablonlarla oluşturuldu. **Kalın** hücreler beklentiyle çelişenler.

| İşlem | Satış | Kıdemli Satış | Depo | Kıdemli Depo | Kullanıcı |
|---|---|---|---|---|---|
| Ürün listele | 200 | 200 | 200 | 200 | 200 |
| Ürün oluştur | 403 | 403 | 403 | 201 | 403 |
| Stok hareketi | 403 | 403 | 201 | 201 | 403 |
| Müşteri listele | 200 | 200 | 403 | 403 | 403 |
| Sipariş oluştur | 201 | 201 | 403 | 403 | 403 |
| Sipariş onayla | 403 | **403** | 403 | 204 | 403 |
| Başkasının onaylı siparişini iptal | **204** | 204 | 403 | 403 | 403 |
| Sevkiyat durumu | 403 | 403 | 204 | 204 | 403 |
| Fatura oluştur / kes | 201 / 204 | 201 / 204 | 403 | 403 | 403 |
| Fatura iptal | 403 | 204 | 403 | 403 | 403 |
| Stok raporu | 200 | 200 | 200 | 200 | 403 |
| CSV dışa aktar | **200** | 200 | **200** | 200 | 403 |
| Gelişmiş rapor (kârlılık) | 403 | 403 | 403 | 200 | 403 |
| Kategori oluştur | 403 | 403 | 403 | 201 | 403 |
| Depo oluştur | 403 | 403 | 201 | 201 | 403 |
| Kullanıcılar / aktivite logu / firma profili / içe aktarma | 403 | 403 | 403 | 403 | 403 |

## 3. Sağlam bulunan kontroller
- **JWT manipülasyonu:** Payload değiştirme, `alg=none`, bozuk imza, süresi dolmuş token ve yanlış audience → hepsi **401** (6/6).
- **Refresh token:** Eski token tekrar kullanılınca 401 alınıyor ve tüm token ailesi iptal ediliyor. Çıkış sonrası refresh 401.
- **Kullanıcı yönetimi:** Zayıf şifre → 400. Admin olmayan biri başkasının şifresini değiştiremiyor, kendine izin veremiyor, admin oluşturamıyor (403).
- **CORS:** Yabancı origin'e izin verilmiyor.
- **Hata yanıtları:** Stack trace, SQL veya dosya yolu sızdırmıyor.
- **API güvenlik başlıkları:** `nosniff`, `X-Frame-Options: DENY`, CSP `default-src 'none'`, `Referrer-Policy`, `Permissions-Policy` mevcut.
- **Girdi doğrulama:** Negatif/sıfır miktar, `int` taşması, geçersiz hareket tipi, elle "Satış/Rezerv" hareketi, aşırı uzun ad, `decimal` taşması, geçersiz e-posta ve vergi no → 400.
- **CSV:** Formül enjeksiyonu (`=HYPERLINK(...)`) kaçışlanıyor.
- **Sayfa boyutu:** Hareket listesinde sunucu tarafında sınırlı (`pageSize=100000` → 50 kayıt).
- **Dosya yükleme (ürün içe aktarma):** yalnızca Admin + `CanImportData`, 10 MB sınırı, uzantı beyaz listesi (.xlsx/.pdf). Dosya diske yazılmıyor, path traversal riski yok. Sıkıştırılmış xlsx'in aşırı büyük açılmasına (zip bomb) karşı sınır yok; yalnızca admin erişebildiği için düşük risk.

## 4. Öneriler
1. **GÜV-01:** `X-Client-IP` yalnızca Blazor konteynerinin IP'sinden (veya yapılandırılmış bilinen proxy listesinden) gelince güvenilsin. Plesk nginx'te `proxy_set_header X-Client-IP $remote_addr;` ile başlık ezilsin. Uzun vadede `ForwardedHeaders` + `KnownProxies` kullanılsın.
2. **GÜV-02 / GÜV-03:**
   - Access token ömrü 10–15 dakikaya indirilsin (refresh token zaten var).
   - Token'a kullanıcının "güvenlik damgası" (security stamp / `PermissionsVersion`) eklensin. Kısa önbellekli bir kontrolle (ör. 30 sn), pasifleştirme veya izin değişikliğinde token anında geçersiz olsun.
3. **GÜV-04 … GÜV-07:**
   - Rol şablonları tek kaynaktan (Core) üretilsin. Şu an `UserPermissionsTemplates` ile `User.cs` rol varsayılanları farklı.
   - Kıdemli Satış'a onay yetkisi verilsin.
   - Satış rolünün iptal yetkisi "kendi oluşturduğu taslak" ile sınırlandırılsın (sunucuda sahiplik ve durum kontrolü).
   - `CanExportReports` sunucuda kontrol edilsin.
   - DTO'daki `CanViewSalesOrderPricing` varsayılanı `false` yapılsın.
4. **GÜV-08:** `default` dalında `response.StatusCode = 500` atansın. `BadHttpRequestException` kendi koduna (413 vb.) eşlensin. Ayrıca bir regresyon testi eklensin (`04-security` "girdi sınırları" testi bu durumu yakalıyor).
5. **GÜV-09:** Sipariş, fatura (oluşturma/kes/iptal), stok hareketi, firma profili ve kullanıcı izin değişiklikleri denetim kaydına yazılsın. En kolay yol, bir EF `SaveChangesInterceptor` ile merkezî kayıt.
6. **GÜV-11:**
   - `setup-server.sh` içindeki değerler kullanıldıysa tümü değiştirilsin.
   - Telegram bot token'ı BotFather'dan iptal edilsin.
   - Repo geçmişi gerekiyorsa temizlensin (`git filter-repo`). Sırlar yalnızca sunucudaki `.env` dosyasında veya bir secret store'da tutulsun.
7. **GÜV-12:** Her firma kurulumunda uygulamaya yalnızca kendi veritabanında `db_datareader/db_datawriter` (+ migration için ayrı yetki) veren bir SQL kullanıcısı açılsın.
