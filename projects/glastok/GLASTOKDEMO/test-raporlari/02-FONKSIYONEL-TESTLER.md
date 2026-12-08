# 02 — Fonksiyonel Testler

Testler (API seviyesinde):
- `tests/e2e/01-core-flows.test.mjs` — 16 test
- `tests/e2e/02-sales-invoice.test.mjs` — 11 test
- `tests/e2e/05-product-import.test.mjs` — 10 test

Arayüz seviyesindeki testler için bkz. [06-ARAYUZ-TESTLERI.md](06-ARAYUZ-TESTLERI.md).

**Özet:** Temel iş akışları doğru çalışıyor. Ürün, stok hareketi ve sipariş → onay → fatura → kes → iptal zincirindeki stok/rezervasyon etkileri, tutar hesapları ve sevkiyat durum geçişleri testleri geçti. Hatalar dört alanda toplanıyor:
1. **Hata yollarının yanlış HTTP kodu dönmesi:** 500 veya 200 dönüyor.
2. **Kural boşlukları:** Siparişe bağlı doğrudan fatura açılabiliyor; KDV oranı doğrulanmıyor.
3. **Genel arama** hiç çalışmıyor.
4. **Yeni gelen Excel/PDF içe aktarma** özelliği.

## 1. Kurulum

| ID | P | Bulgu |
|---|---|---|
| KUR-01 | **P0** | **Boş veritabanına kurulum yapılamıyor.** `20260901141002_OptimizeHighVolumeReadIndexes` migration'ı, hiçbir migration'ın oluşturmadığı `IX_StockMovements_MovementType` index'ini düşürmeye çalışıyor; SQL 3701 hatası alınıyor ve API hiç ayağa kalkmıyor. Her yeni firma kurulumu ilk adımda çöker. **Durum:** PR #9 ile düzeltildi ve bu dala alındı (`1585105`); `main` hâlâ hatalı. Düzeltmeyle 13 migration sorunsuz uygulandı ve demo veri yüklendi (134 ürün, 480 sipariş, 1.227 hareket). API 15 saniyede açıldı. |

## 2. Ana veriler, stok, raporlar

| Test | Sonuç |
|---|---|
| Sağlık ucu anonim, iç detay sızdırmıyor | ✅ |
| Kimliksiz istekler 401 | ✅ |
| Kategori CRUD; mükerrer ad (büyük/küçük harf duyarsız) reddi | ✅ |
| Depo: mükerrer kod 400 | ✅ |
| Ürün doğrulamaları (mükerrer kod/barkod, negatif fiyat, 201 karakter ad, `decimal` taşması, olmayan kategori, negatif min stok, boş kod) | ✅ 8/8 doğru 4xx |
| Stoklu ürün silinemiyor ("Stokta 2 adet bulunduğu için ürün pasifleştirilemez.") | ✅ |
| Stoksuz ürün pasifleşiyor, listeden düşüyor, pasif ürüne stok girişi reddediliyor | ✅ |
| Stok hareketleri: giriş, çıkış, düzeltme (hedef miktar semantiği), iade, transfer | ✅ |
| Hatalı hareket istekleri (sıfır/negatif miktar, aynı depoya transfer, hedefsiz transfer, olmayan ürün/depo, geçersiz tip, elle "Satış/Rezerv" tipi, `int` taşması) | ✅ 10/10 doğru 400 |
| Hareket defteri tutarlılığı (hareket toplamı = depo stoğu) | ✅ |
| Müşteri CRUD ve doğrulamalar | ✅ 5/5 doğru 400 |
| CSV dışa aktarma formül enjeksiyonunu kaçışlıyor | ✅ |
| Düşük stok bildirimi oluşuyor | ✅ |
| **Ürünü olan kategori / stoğu olan depo silme** | ❌ **FON-02** |
| **Raporlar + genel arama** | ❌ **FON-01** |

| ID | P | Bulgu | Kök neden |
|---|---|---|---|
| FON-01 | **P0** | **Genel arama (Ctrl+K) çalışmıyor.** 2+ karakterli her sorgu (`/api/search?q=led`) 500 dönüyor ("Arama sırasında bir hata oluştu."). | `EstokDemo.Infrastructure/Services/SearchService.cs:52-72`: LINQ içinde value-object üyeleri (`p.Code.Value`, `p.Barcode.Value`) kullanılıyor; EF Core bunları SQL'e çeviremiyor. Unit testler InMemory provider ile koştuğu için yakalanmamış. Ürün listesi araması ayrı kodla çalıştığı için etkilenmiyor. |
| FON-02 | P1 | Ürünü olan kategoriyi veya stoğu olan depoyu silmek **500** ve genel bir mesaj veriyor. Servis doğru mesajı üretiyor ("Bu kategoride 1 aktif ürün var..."), ama kullanıcıya ulaşmıyor. | `CategoriesController.cs:189-231` ve `WarehousesController` delete: `ValidationException` yakalanmıyor, genel catch 500 dönüyor. |

## 3. Satış, sipariş ve fatura

| Test | Sonuç |
|---|---|
| Taslak → onay (rezervasyon 4, kullanılabilir 6) → siparişten fatura → kes (stok −4, rezervasyon 0, sipariş "Faturalandı") → iptal (stok iade, yeniden rezerve, sipariş "Onaylandı") | ✅ |
| Aktif faturası olan siparişe ikinci fatura reddi; kesilmiş fatura silinemez; iptal edilmiş fatura tekrar iptal edilemez | ✅ |
| Yetersiz stokla onay reddi; başarısız onay rezervasyon bırakmıyor | ✅ |
| Sipariş iptali rezervasyonu serbest bırakıyor; faturalanmış sipariş iptal edilemiyor | ✅ |
| Tutarlar: satır bazında 2 haneye yuvarlama, ara toplam − indirim + KDV = genel toplam | ✅ (3 × 99,99 %10 indirim %20 KDV + 7 × 0,33 %1 KDV → 326,29) |
| Sevkiyat: Hazırlanıyor → Paketlendi → Kargoda → Teslim; geri gitme, geçersiz durum ve taslak siparişte değişiklik reddi | ✅ |
| Fatura PDF | ✅ 237 ms, 81 KB |
| Fatura / sipariş numaraları benzersiz, `FTR-YYYY-NNNNN` / `SIP-YYYY-NNNNN` | ✅ |

| ID | P | Bulgu |
|---|---|---|
| FON-03 | **P0** | **Sipariş kuralları doğrudan faturayla atlanabiliyor.** `POST /api/invoices` gövdesinde `salesOrderId` kabul ediyor ve siparişten fatura kontrollerinin hiçbirini yapmıyor. Örnek: 3 adetlik onaylı siparişe 1 adet × **1 TL** fatura bağlanıp kesildi. Sipariş "Faturalandı" oldu, 3 adetlik rezervasyon serbest kaldı. `CanCreateInvoices` + `CanIssueInvoices` yetkisi olan bir **Satış** kullanıcısı bunu yapabilir. (`InvoiceDto.cs:59`, `InvoiceService.cs:89`) |
| FON-04 | P1 | **Yeniden faturalamada denetim izi kayboluyor.** İptal edilen faturanın yerine yenisi kesilince, EF bire bir ilişkisi (`OnDelete(SetNull)`) **iptal edilen faturanın `SalesOrderId` bağlantısını siliyor**. "Bu iptal faturası hangi siparişe aitti?" sorusunun cevabı kayboluyor. (`InvoiceConfiguration.cs:37-40`.) Not: Statik incelemede "yeniden faturalama 500 verir" diye düşünmüştük; çalıştırınca **201** döndüğü ve asıl sorunun bu bağlantı kaybı olduğu görüldü. |
| FON-05 | P1 | **KDV oranı doğrulanmıyor.** %25 (geçersiz) ve 10 Temmuz 2023'ten beri yürürlükte olmayan %8/%18, fatura ve siparişte kabul ediliyor. Sipariş formu hâlâ 8/18 seçeneği sunuyor. Negatif KDV, %150 indirim, negatif fiyat ve sıfır/negatif miktar doğru şekilde reddediliyor. |
| FON-06 | P1 | **Hızlı Satış sahipsiz taslak bırakıyor.** Akış "oluştur → kes" iki adımlı. Kesme başarısız olunca taslak kalıyor; her yeniden denemede yeni taslak açılıyor (3 denemede 3 taslak; yarış testinde 20 kasiyerden 7). Bkz. [03](03-ESZAMANLILIK-VE-VERI-BUTUNLUGU.md) §3.5. |
| FON-07 | P2 | **Taslak sipariş stok kontrolü sadece arayüzde.** API stoktan büyük taslak siparişi kabul ediyor (201); UI ise engelliyor. Onay aşamasında kontrol var, veri bozulmuyor. Yine de kural tek yerde, sunucuda olmalı. |
| FON-08 | P2 | **Mükerrer barkod mesajı yanıltıcı.** Ürün oluştururken mükerrer barkod 409 dönüyor, ama mesaj "örn. mükerrer kod" diyor. |
| FON-09 | P2 | **Sıfır fiyatlı satır kabul ediliyor** (ücretsiz numune için meşru olabilir). İş kuralı olarak netleştirilmeli; gerekiyorsa sadece yetkili kullanıcıya açılmalı. |

## 4. Excel / PDF ile ürün içe aktarma (yeni özellik, PR #10)

| Test | Sonuç |
|---|---|
| Şablon indirme (geçerli .xlsx) | ✅ |
| Başlıklı Excel: TR (`1.250,50`), EN (`1,234.75`) ve sayı hücresi (`12,5`) fiyatları doğru | ✅ |
| Ekibin örnek PDF'i (`urun-test-135.pdf`, satırlar `KOD \| Ad \| Fiyat`) | ✅ 135/135 ürün, 0,8 sn |
| Admin dışı kullanıcı → 403; .csv → 400; boş dosya → 400; olmayan kategori → 404 | ✅ |
| 1.000 satırlık Excel | ✅ 9,8 sn (~10 ms/satır) |

| ID | P | Bulgu |
|---|---|---|
| İÇE-01 | **P0** | **3 ondalıklı fiyatlar 1000 katına çıkıyor.** Excel'de sayı olarak girilmiş 0,125 TL, **125 TL**; 2,375 TL, 2.375 TL olarak kaydediliyor. Sayı hücresi önce metne çevriliyor (`ProductFileParser.cs:83`), sonra "tek nokta + 3 hane" binlik ayırıcı sanılıyor (`:286`). Testler bu durumu kapsamıyor. |
| İÇE-02 | **P0** | **Mükerrer barkod tüm içe aktarmayı kesiyor.** Dosyada mükerrer barkod veya sistemde zaten olan bir barkod varsa işlem 409 "Veritabanı güncelleme hatası" ile **yarıda kalıyor**: önceki satırlar kaydediliyor, sonrakiler kayboluyor, hangi satırın sorunlu olduğu bildirilmiyor. Servis sadece doğrulama istisnalarını yakalıyor (`ProductFileImportService.cs:84`); barkod tekilliği veritabanında patlıyor. |
| İÇE-03 | P1 | **Başlık algılama yalnızca ilk satıra bakıyor** (`ProductFileParser.cs:134`). (a) PDF'te "URUN FIYAT LISTESI 2026" gibi bir başlık cümlesi, sütun adı eşleşmesi sayılıyor (URUN → ad, FIYAT → fiyat); sonraki **tüm** satırlar kayıyor: ürün adı yerine kod, fiyat 0 (2/2 hatalı). (b) Başlık nötrse ("LEDAJANS FIYAT LISTESI 2026"), gerçek başlık satırı "Ad Fiyat" adlı **ürün olarak** kaydediliyor; başlığın kendisi de ürün oluyor. Tedarikçi fiyat listelerinin çoğunda üstte firma/başlık satırı bulunur. |
| İÇE-04 | P1 | **Düz metin PDF tabloları okunamıyor.** Sütunları boşlukla ayrılmış PDF'lerde (çoğu muhasebe/ERP çıktısı böyledir), PdfPig kelimeleri tek boşlukla birleştirdiği için sütun ayrımı kayboluyor; ad "Led", fiyat 0 oluyor. Sadece `\|`, `;` veya sekme ile ayrılmış satırlar doğru okunuyor. Ekibin örnek dosyası bu biçimde olduğu için sorun görünmemiş. |
| İÇE-05 | P1 | **Okunamayan fiyat sessizce 0 oluyor.** Fiyatı okunamayan satırlar hata yerine 0 TL fiyatla ürün olarak kaydediliyor. |
| İÇE-06 | P2 | **1.000 satır sınırı sessiz.** 1.050 satırlık dosyada 50 satır uyarısız atlanıyor (sonuç: 1.000 içe aktarıldı, 0 hata). |
| İÇE-07 | P1 | **Bozuk dosya "başarılı" görünüyor.** Bozuk .xlsx/.pdf yüklemesi HTTP **200** + gövdede `statusCode: 500` dönüyor (GÜV-08). UI "0 ürün içe aktarıldı" gösterir. |
| İÇE-08 | P2 | **Otomatik kodlar çakışıyor.** Üretilen kodlar (`IMP-{AD}-{SIRA}`) her içe aktarmada 001'den başlıyor; ikinci dosyada aynı adlı ürünler "Ürün kodu zaten kullanılıyor" hatası alıyor. |

**Öneri:** Bu özellik üretimde kullanılmadan önce iki adımlı olsun:
1. **Ön izleme:** Dosya ayrıştırılır, satırlar tabloda gösterilir. Hatalı satırlar (fiyat yok, mükerrer kod/barkod, bilinmeyen kategori) işaretlenir. Kullanıcı başlık satırını ve sütun eşlemesini seçebilir.
2. **Onay ve aktarım:** Onaylanan satırlar tek transaction'da ya da satır bazında hata toplayarak aktarılır.

Ayrıca:
- **Excel:** Sayı hücreleri `decimal` olarak doğrudan okunsun.
- **Barkod:** Barkod tekilliği hem dosya içinde hem veritabanında **önceden** kontrol edilsin.
- **PDF:** Desteklenen PDF biçimi kullanıcıya açıkça söylensin ("satırlar `|` ile ayrılmış olmalı"). Ya da PDF, kelimelerin X koordinatlarına göre sütunlara bölünsün.
