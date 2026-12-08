# 03 — Eşzamanlılık ve Veri Bütünlüğü

**Soru:** Birden fazla kullanıcı aynı anda aynı ürün, sipariş veya fatura üzerinde işlem yaptığında veriler doğru kalıyor mu; kalmıyorsa nasıl düzenlenmeli?

**Kısa cevap:** Veri **doğru kalıyor**: test edilen hiçbir senaryoda stok negatife düşmedi, güncelleme kaybolmadı, rezervasyon bozulmadı, fatura numarası çakışmadı. Ama uygulama çakışmaları kullanıcıya **kötü yansıtıyor**:
- meşru işlemlerin önemli bir kısmı reddediliyor (paralel stok girişlerinin %40'ı);
- çift tıklama ve yarışlar anlamlı bir uyarı yerine **HTTP 500** ile bitiyor.

Yani sorun veri kaybı değil; **kullanılabilirlik ve hata yönetimi**.

Testler: `tests/e2e/03-concurrency.test.mjs` (15 senaryo, varsayılan 20 paralel istek). Ortam: SQL Server 2022 Express (2 GB), API 768 MB, `Performance` ortamı (rate limit kapalı), 4 vCPU.

---

## 1. Sonuçlar

| # | Senaryo | Veri doğru mu? | Kullanıcı deneyimi | Sonuç |
|---|---|---|---|---|
| EŞZ-T01 | 20 paralel stok çıkışı, stok 10 | ✅ Tam 10 çıkış, son stok 0, defter = stok | 10 istek "Yetersiz stok" (doğru) | ✅ |
| EŞZ-T02 | 20 paralel stok girişi | ✅ Son stok = başarılı giriş sayısı | ❌ 20 girişin **8'i** "Eşzamanlı güncelleme hatası" ile reddedildi | ❌ |
| EŞZ-T03 | Stok 3, 10 taslak sipariş aynı anda onaylanıyor | ✅ Rezerve = 3, aşım yok | ❌ 5 istek **500** "Sipariş onaylanırken bir hata oluştu" | ❌ |
| EŞZ-T04 | Aynı siparişe 10 paralel onay (çift tıklama) | ✅ Rezervasyon bir kez | ✅ 1 başarılı, 9 "Sadece taslak siparişler onaylanabilir" | ✅ |
| EŞZ-T05 | Aynı onaylı siparişe 10 paralel iptal | ✅ Rezerve 0, stok 10 | ❌ 9 istek **500** | ❌ |
| EŞZ-T06 | 20 paralel fatura oluşturma | ✅ Numaralar benzersiz | ❌ 20'nin **8'i 500**: numara çakışması | ❌ |
| EŞZ-T07 | 20 paralel sipariş oluşturma | ✅ Numaralar benzersiz | ❌ 20'nin **9'u 500** | ❌ |
| EŞZ-T08 | Aynı faturaya 10 paralel "Kes" | ✅ Stok yalnızca bir kez düştü | ❌ 9 istek **500** | ❌ |
| EŞZ-T09 | Kesilmiş faturaya 10 paralel iptal | ✅ Stok yalnızca bir kez iade edildi | ❌ 9 istek **500** | ❌ |
| EŞZ-T10 | Hızlı Satış: 20 kasiyer son 5 ürünü satıyor | ✅ Tam 5 satış, stok 0 | ❌ 10 istek **500**, geride **7 sahipsiz taslak fatura** | ❌ |
| EŞZ-T11 | Rezerve stoğu olan depodan transfer | ❌ Transfer, başka siparişin rezervasyonunu tüketti | ❌ Onaylı sipariş artık faturalanamıyor | ❌ |
| EŞZ-T12 | Aynı refresh token ile 2 paralel yenileme (iki sekme) | ✅ İkisi de 200, sonraki yenileme çalışıyor | ✅ Oturum düşmüyor | ✅ |
| EŞZ-T13 | Aynı kullanıcı adı / ürün kodu / kategori / depo kodu ile 8'er paralel kayıt | ✅ Her biri için tek kayıt | ⚠️ Kullanıcı ve ürün doğru şekilde 409; kategori ve depoda **7×500** | ❌ |
| EŞZ-T14 | Aynı ürüne 10 paralel güncelleme | ✅ Tek güncelleme işlendi (rowversion) | ❌ 9 istek **500** "Veritabanı güncelleme hatası" (409 olmalı) | ❌ |
| EŞZ-T15 | Karma yük: 60 rastgele paralel işlem (giriş, çıkış, sipariş, onay, fatura kes, iade, iptal) | ✅ Stok ≥ 0, rezerve ≤ stok, defter toplamı = stok, rezerve = açık siparişler toplamı | ❌ 16 işlem çakışma hatası, 13 işlem **500** | ❌ (veri ✅) |

Ölçülen gecikmeler (20 paralel): stok çıkışında p95 ≈ 620 ms (yeniden deneme beklemeleri dahil), fatura/sipariş oluşturmada p95 ≈ 130–140 ms.

## 2. Kök nedenler

### 2.1 Belge numarası `MAX + 1` ile üretiliyor (EŞZ-01 · P0)
`InvoiceRepository.GenerateInvoiceNumberAsync` (`EstokDemo.Infrastructure/Repositories/InvoiceRepository.cs:127-150`) ve sipariş tarafındaki eşi `SalesOrderRepository` akışı şöyle çalışıyor:
1. Uygulama içi bir `SemaphoreSlim` altında `FTR-2026-` önekli en büyük numarayı okur.
2. +1 ekler ve kilidi bırakır.
3. Insert/commit kilit **dışında** yapılır.

Sonuçta aynı anda gelen istekler aynı numarayı alıyor ve unique index (`IX_Invoices_InvoiceNumber`, `IX_SalesOrders_OrderNumber`) reddediyor. `InvoiceService.CreateInvoiceAsync` (`:133-145`) 3 kez yeniden deniyor ama yoğunlukta yetmiyor; 4. çakışma 500 olarak dönüyor. Ek riskler:
- Kilit süreç içi (in-process). İkinci bir API kopyası çalıştırılırsa hiçbir koruma kalmaz.
- `D5` biçimi nedeniyle yılda 99.999'u aşan numaralar sıralamayı bozar (`FTR-2026-100000` < `FTR-2026-99999`).

### 2.2 Çakışma istisnaları HTTP koduna çevrilmiyor (EŞZ-02 · P0)
Kayıtlardaki `rowversion` sütunları (Products, StockLevels, SalesOrders) **doğru çalışıyor**: çift işlemi engelliyorlar. Ancak sorun hata yolunda:
- Controller'lar `DbUpdateConcurrencyException`'ı kendi `catch (Exception)` bloklarında yakalayıp `StatusCode(500, "... bir hata oluştu")` dönüyor. Etkilenen yerler: `InvoicesController` kes/iptal, `SalesOrdersController` onay/iptal, `ProductsController` güncelle.
- `GlobalExceptionHandlerMiddleware` 409 eşlemesini yapıyor (`:105-117`), ama istisna oraya hiç ulaşmıyor.
- Kullanıcı "zaten kesildi" yerine anlamsız bir hata görüyor ve işlemi tekrar deniyor.

### 2.3 "Önce kontrol et, sonra ekle" yarışı (EŞZ-03 · P1)
Kategori ve depo oluşturmada servis önce adı/kodu kontrol ediyor, sonra ekliyor. Paralel isteklerde ikinci ekleme unique index'e takılıyor ve controller'ın `DbUpdateException` dalı 500 dönüyor (`CategoriesController`/`WarehousesController` create). Kullanıcı ve ürün tarafı aynı durumu 409 ile doğru yönetiyor; doğru örnek orada.

### 2.4 İyimser eşzamanlılıkta yeniden deneme yetersiz (EŞZ-04 · P1)
`InventoryService` (`EstokDemo.Core/Domain/Services/InventoryService.cs:17-18`) en fazla 3 deneme yapıyor ve 100/200 ms bekliyor; jitter yok. Aynı ürün-depo satırına yoğun yazmada (popüler ürün, kampanya günü, depo sayımı) isteklerin %40'ı "Eşzamanlı güncelleme hatası" ile reddediliyor. Bu, kullanıcının işlemi kaybetmesi demek.

### 2.5 Transfer, başka siparişin rezervasyonunu tüketiyor (EŞZ-05 · P0)
`InventoryService.cs:301`, transferde `product.IssueStock(sourceWarehouseId, quantity, notes)` çağrısını yapıyor. Varsayılan `consumeReservation = true` olduğu için transfer, rezerve birimleri de taşıyor. Diğer yollar (`:86`, `:223`, `:386`) doğru şekilde `consumeReservation: false` geçiyor.

Test ortamında görülen etki:
- Sipariş 8 adet rezerve etmişken 5 adet transfer yapılabildi; rezerve 3'e indi.
- Siparişin faturası artık kesilemiyor: "Yetersiz stok. Mevcut: 2, İstenen: 5".

### 2.6 Hızlı Satış iki adımlı ve atomik değil (EŞZ-06 · P1)
`QuickSale.razor:755-758` önce taslak fatura oluşturuyor, sonra kesiyor. Kesme adımı stok yetersizliği veya çakışma yüzünden başarısız olursa taslak geride kalıyor. Kullanıcı tekrar denediğinde yeni bir taslak oluşuyor. Yarış testinde 20 kasiyerden 7 sahipsiz taslak çıktı; bunlar fatura listesini kirletiyor ve numara aralığında boşluk bırakıyor.

## 3. Veriler eşzamanlı işlemlerde nasıl düzenlenmeli (öneriler)

Mevcut tasarımın sağlam kısımları korunmalı: aggregate (Product) üzerinden stok değişimi, `rowversion`, transaction, değişmez kontrolleri. Aşağıdaki değişiklikler hem doğruluğu korur hem de kullanıcı deneyimini düzeltir.

### 3.1 Sıcak stok satırları için koşullu atomik güncelleme veya satır kilidi
Aynı `StockLevel` satırına yoğun yazma beklenen işlemlerde (çıkış, satış, rezervasyon) iyimser "oku → değiştir → yaz" yerine iki seçenek var:

- **Koşullu atomik UPDATE (önerilen):** Kontrol ve yazma tek bir SQL ifadesinde yapılır, yarış oluşamaz:
  ```sql
  UPDATE StockLevels
     SET Quantity = Quantity - @qty
   WHERE ProductId = @p AND WarehouseId = @w
     AND Quantity - ReservedQuantity >= @qty;   -- etkilenen satır 0 ise "Yetersiz stok"
  ```
  EF Core 8'de `ExecuteUpdateAsync` ile yazılabilir. Hareket kaydı aynı transaction içinde eklenir.
- **Pesimist satır kilidi:** Transaction başında `SELECT ... FROM StockLevels WITH (UPDLOCK, ROWLOCK) WHERE ...` ile satır kilitlenir. Aynı ürüne gelen istekler sıraya girer, hiçbiri haksız yere reddedilmez. Bekleme süresi milisaniyeler mertebesindedir.

Her iki yolda da `rowversion` başka alanların korunması için kalabilir.

### 3.2 Belge numaraları için sayaç tablosu
```sql
CREATE TABLE DocumentCounters (DocType varchar(10), [Year] int, LastNo int, PRIMARY KEY (DocType, [Year]));
-- numara alma (faturayı ekleyen transaction'ın İÇİNDE):
UPDATE DocumentCounters SET LastNo = LastNo + 1 OUTPUT inserted.LastNo
 WHERE DocType = 'FTR' AND [Year] = @y;
```
- Satır kilidi, ikinci isteği ilk transaction bitene kadar bekletir. Numara **çakışmasız ve boşluksuz** olur.
- Boşluksuzluk e-Fatura/GİB sıralı numara gereksinimi için de önemlidir.
- Çoklu API kopyasında da çalışır.
- Alternatif olarak `CREATE SEQUENCE` de olur, ama rollback'te boşluk bırakır.

### 3.3 Çakışma ve tekillik hatalarını tek merkezde eşleyin
- **Controller'lardaki genel catch'leri daraltın.** `DbUpdateConcurrencyException` → **409** ("Kayıt başka bir kullanıcı tarafından değiştirildi, sayfayı yenileyin"). SQL 2601/2627 (unique ihlali) → **409**, hangi alanın çakıştığını söyleyen bir mesajla.
- **Durum geçişlerinde yeniden okuma.** Kes, iptal ve onay gibi geçişlerde çakışma olursa kayıt tekrar okunsun. Hedef duruma zaten gelinmişse "Fatura zaten kesildi" (400/409) dönülsün; bu, çift tıklamaya karşı idempotent davranış sağlar.
- **Ortak yardımcı.** Bunları her controller'da tekrar etmek yerine bir filtre veya `GlobalExceptionHandlerMiddleware` üzerinden yapın. Middleware'in `default` dalındaki 200 hatası da birlikte düzeltilmeli (bkz. [05](05-GUVENLIK-VE-YETKI.md), GÜV-08).

### 3.4 Idempotency anahtarı (çift gönderim koruması)
Fatura oluşturma, Hızlı Satış ödeme ve sipariş oluşturma uçları `Idempotency-Key` başlığı kabul etsin. Anahtar, kullanıcı ve sonuç (ör. oluşan fatura id'si) 24 saat saklansın. Aynı anahtarla tekrar gelen istek yeni kayıt açmak yerine ilk sonucu dönsün. Bu yöntem çift tıklama, ağ kesintisi sonrası tekrar deneme ve Blazor bağlantı kopması senaryolarının hepsini kapatır.

### 3.5 Hızlı Satış için tek, atomik uç
`POST /api/quick-sale/checkout` ucu tek bir transaction içinde dört adımı yapsın:
1. faturayı oluştur;
2. stoğu düş (3.1);
3. numarayı al (3.2);
4. kes.

Başarısızlıkta hiçbir şey kalmasın. İstemci tarafında idempotency anahtarıyla birlikte kullanılsın.

### 3.6 Transfer düzeltmesi ve kural testi
`InventoryService.cs:301` satırına `consumeReservation: false` eklensin; transfer yalnızca **kullanılabilir** (rezerve dışı) stoktan yapılsın. EŞZ-T11 testi bu düzeltmenin regresyon testi olur.

### 3.7 Çoklu sunucu (ölçekleme) hazırlığı
Uygulama içi kilitler tek API kopyasında çalışır. İkinci bir kopya açıldığında bozulacak yerler:
- numara üretimindeki `SemaphoreSlim`;
- login kilitleme durumu (`IMemoryCache`);
- outbox işçileri (aynı satırı iki işçi gönderebilir);
- kategori/depo önbelleği.

Ledajans için tek kopya yeterli. Çok firmalı ve ölçekli kurulumda bunlar veritabanı tabanlı kilit/sayaç (3.2), `sp_getapplock` veya dağıtık önbellek ile değiştirilmeli.

## 4. Sağlam bulunan davranışlar
- Ürün aggregate'i üzerinden stok değişimi ve `StockLevel` değişmezleri ("Stok miktarı negatif olamaz", "Rezerve ≤ miktar"): yük altında hiç ihlal edilmedi.
- Sipariş → fatura akışında rezervasyonun tüketilmesi ve iptalde geri alınması: kaos testinde bile açık siparişlerle birebir tutarlı.
- Fatura kes/iptal işlemleri yarış altında **tam bir kez** uygulanıyor (stok iki kez düşmüyor veya iade edilmiyor).
- Refresh token yenileme yarışı oturumu düşürmüyor.
- Kayıt bazında hareket defteri (giriş − çıkış ± transfer − satış + iade) her durumda depo stoğuna eşit.
