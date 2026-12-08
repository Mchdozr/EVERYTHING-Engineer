# 04 — Performans ve Sınırlar

**Ortam:** 4 vCPU / 15 GB sunucu. Yük üreten araç (k6, Chromium) da aynı makinede çalıştı, bu yüzden ölçümler üst sınır niteliğindedir.
**Bileşenler:** SQL Server 2022 Express (2 GB, 1.536 MB tampon), API 768 MB, Blazor 512 MB (üretimdeki limitlerle aynı).

**Özet:** Donanım ve sorgu kalitesi Ledajans ölçeğinin çok üstünde: N+1 sorgu yok, 200 sanal kullanıcıda p95 136 ms. Gerçek sınırlar **yapılandırmada** (rate limit) ve **eşzamanlılık hata yönetiminde** (numara çakışması).

## 1. Tek kullanıcı yanıt süreleri (demo verisi; 15 ardışık istek)

| Uç | p50 | p95 |
|---|---|---|
| Dashboard özeti | 19 ms | 27 ms |
| Ürün listesi (20) / arama | 7 / 10 ms | 9 / 27 ms |
| Stok hareketleri (50) | 7 ms | 8 ms |
| Stok raporu / düşük stok | 7 / 11 ms | 11 / 25 ms |
| Satış trendi / en çok satan | 4 / 4 ms | 5 / 6 ms |
| Kârlılık / stok yaşlandırma | 36 / 21 ms | 53 / 53 ms |
| Sipariş / fatura / müşteri listeleri | 4–5 ms | 5–7 ms |
| CSV dışa aktarma (53 KB) | 7 ms | 13 ms |
| **Yazma işlemleri:** stok giriş/çıkış, fatura oluştur/kes, sipariş oluştur/onayla | 9–18 ms | 11–21 ms |
| Fatura PDF (≈80 KB) | 19 ms (ilk istek 237 ms) | 28 ms |

## 2. İstek başına SQL sayısı (N+1 kontrolü)
Ölçüm: EF komut loglaması açık ikinci bir API kopyası (aynı DB) üzerinden, her uç 3 kez çağrıldı ve en düşük değer alındı.

| Uç | SQL / istek |
|---|---|
| Dashboard | 5 |
| Ürün listesi, `pageSize` 20 **ve** 200 | 2 / 2 |
| Sipariş listesi, 20 ve 200 | 2 / 2 |
| Fatura listesi, 20 ve 200 | 2 / 2 |
| Sipariş / fatura detayı, fatura PDF | 3 |
| Raporlar (stok, düşük stok, kârlılık, yaşlandırma, ürün) | 1–2 |
| Kategoriler / depolar | 0 (bellek önbelleği) |

**N+1 yok:** Sorgu sayısı sayfa boyutundan bağımsız. Liste uçlarının azami sayfa boyutu sunucuda sınırlı: ürün/fatura/sipariş 200, hareket/aktivite 50; rapor için aralık dışı `pageSize` → 400.

## 3. Kapasite (k6, `tests/k6/capacity-test.js`, limiter kapalı `Performance` ortamı)
**İşlem karışımı:**
- %20 dashboard;
- %20 ürün listesi;
- %10 stok raporu;
- %10 hareket listesi;
- %10 sipariş listesi;
- %10 stok girişi;
- %10 stok çıkışı;
- %10 fatura oluştur + kes.

Her sanal kullanıcı (VU) yaklaşık 1 sn düşünme süresi bırakıyor, yani saniyede ≈1 istek. Gerçek bir kullanıcı 5–20 sn'de bir istek yapar; dolayısıyla 1 VU ≈ 5–20 gerçek kullanıcı.

| VU | İstek/sn | Tüm istekler p95 | Dashboard p95 | Fatura oluştur p95 | 5xx | API CPU (tepe) | SQL CPU (tepe) |
|---|---|---|---|---|---|---|---|
| 10 | 11,6 | 34 ms | 43 ms | 19 ms | 0 | %59 | %16 |
| 25 | 25,5 | 36 ms | 45 ms | 20 ms | 0 | %30 | %38 |
| 50 | 50,0 | 36 ms | 48 ms | 26 ms | 0 | %34 | %53 |
| 100 | 97,2 | 42 ms | 55 ms | 37 ms | **1** | %68 | %103 |
| 200 | 183,7 | 136 ms | 204 ms | 190 ms | **68** | %93 | %230 |

- **Sonuç:** Ham kapasite Ledajans için fazlasıyla yeterli. 50 VU (≈250–1.000 gerçek kullanıcı) bile p95 < 50 ms.
- **Yük altındaki hatalar:** 100 ve 200 VU'daki 5xx'lerin tamamı fatura oluştur/kes çağrılarında. Kaynak, belge numarası çakışması (EŞZ-01) ve çakışma istisnasının 500'e dönüşmesi (EŞZ-02); ayrıntı [03](03-ESZAMANLILIK-VE-VERI-BUTUNLUGU.md).
- **Bellek:** API bellek kullanımı yük altında 360–390 MB / 768 MB arasında sabit kaldı.

## 4. Rate limit'in gerçek kullanıma etkisi (Production ayarları)
**Kurulum:**
- `Production` ortamında ayrı bir API kopyası + ona bağlı ayrı bir Blazor.
- N kullanıcı tarayıcıda 60 sn boyunca ~2,5 sn arayla gezindi: ürünler, stok raporu, gelişmiş raporlar, dashboard, siparişler, faturalar.
- Hata tespiti: sayfadaki toast ve içerik metni.
- Kök neden doğrulaması: Blazor logundaki `429 (Too Many Requests)` satırları.

| Kullanıcı | Sayfa açılışı | Hatalı sayfa | Ayrıntı |
|---|---|---|---|
| 1 | 24 | 0 | — |
| 3 | 70 | **13 (%19)** | Stok raporu 6/11, Gelişmiş raporlar 7/12; logda 26 × 429 |
| 5 | 115 | **28 (%24)** | Her iki rapor sayfası 14/19 (**%74**); logda 56 × 429 |

- **Kullanıcının gördüğü:** "Sunucuya ulaşılamadı. Bağlantınızı kontrol edip bir süre sonra tekrar deneyin." (gerçek neden 429; bkz. UI-07).
- **Doğrudan ölçüm (tek token):** ürün listesi 30 istekten sonra, raporlar 15 istekten sonra 429.
- **Kök neden:** `Program.cs:495-497`'de `UseRateLimiter` `UseAuthentication`'dan önce çalışıyor; bölümleme kullanıcı yerine Blazor konteynerinin IP'sine düşüyor. Kotalar şirket geneli:
  - raporlar 15/dk;
  - ürün listesi + arama 30/dk;
  - PDF 10/dk;
  - genel 240/dk.
- Gelişmiş Raporlar sayfası tek açılışta 4 rapor çağırıyor; seçim kutuları (PR #10/#11) her açılışta ve her tuşta ürün araması yapıyor.

**Öneri (GÜV-14):**
1. Limiter'ı kimlik doğrulamadan sonra çalıştırın ve kullanıcıya göre bölümleyin.
2. Blazor → API trafiği için IP bölümlemesini kullanmayın.
3. Rapor kotasını kullanıcı başına ≥60/dk yapın.
4. Production ayarlarında 5–10 kullanıcılık bir regresyon testi ekleyin.

## 5. Büyük veri (yıllarca kullanılmış sistem simülasyonu)
**Veri:** Ayrı veritabanında 10.000 ürün, **1.000.000 stok hareketi** (son 12 aya yayılmış; %25'i satış) ve 100.000 bildirim.
- Ekibin `PerformanceDataSeeder`'ı CTE adı hatası nedeniyle çöktüğü için (OPS-19) aynı SQL mantığı CTE adı düzeltilerek elle çalıştırıldı.
- Yükleme SQL Express'te ~27 dk sürdü (100 binlik partiler hâlinde).
- Ölçek karşılaştırması: Ledajans'ın tahmini hacmi yılda 10–50 bin hareket. Bu veri seti onlarca yıllık kullanıma karşılık geliyor; yani **en kötü durum** testidir.

**Boyut:**
- Veritabanı: 392 MB veri + 264 MB log.
- `StockMovements` tablosu 343 MB: 131 MB veri, 204 MB index.
- Express'in 10 GB sınırına kadar kabaca 25 milyon hareketlik yer var.

| Uç (tek kullanıcı, 5 ardışık istek) | p50 | En fazla | Yanıt | Değerlendirme |
|---|---|---|---|---|
| Ürün listesi (20), ürün raporu, stok raporu, düşük stok | 5–34 ms | ≤ 101 ms | ≤ 10 KB | ✅ |
| Hareket filtresi (ürüne göre) | 9 ms | 40 ms | 15 KB | ✅ index kullanılıyor |
| CSV dışa aktarma (tüm stok) | 91 ms | 137 ms | 731 KB | ✅ |
| Bildirim sayısı / listesi (100 bin bildirim) | 70 / 178 ms | 280 / 303 ms | — | ✅ |
| En çok satan | 75 ms | 138 ms | 2 KB | ✅ |
| **Dashboard özeti** | **683 ms** | 1.587 ms | 2 KB | ⚠️ Depo giriş/çıkış grafiği tüm hareketleri topluyor (~300 ms), son hareketler sorgusu ~350 ms |
| **Hareket listesi (50)**, son sayfa | **745 / 854 ms** | 1.293 ms | 15 KB | ⚠️ 1 milyon satırda `COUNT` + offset sayfalama |
| **Stok yaşlandırma (50)** | **1.967 ms** | 2.297 ms | 13 KB | ⚠️ |
| **Satış trendi** (varsayılan aralık / 365 gün) | **1.505 / 1.429 ms** | 1.578 ms | **24 MB** | ❌ Ürün × gün satırları sayfalamasız dönüyor; bu büyüklükte bir JSON 512 MB'lık Blazor'u ve tarayıcıyı zorlar |
| **Kârlılık (50)** | **12.747 ms** | 13.308 ms | 13 KB | ❌ Tek SQL komutu 12,4 sn sürüyor |
| Genel arama | 500 | — | — | ❌ FON-01 |

**Kârlılık raporunun kök nedeni:** `StockMovementRepository.BuildProfitabilityQuery` (`:392-433`) içindeki `GroupJoin(...).FirstOrDefault()` ifadesi, EF tarafından ürün başına çalışan ilişkili alt sorgulara çevriliyor:

```sql
SELECT TOP(1) COALESCE(SUM(Quantity),0) FROM StockMovements WHERE MovementType IN (2,6) GROUP BY ProductId …
```

Bu alt sorgu hem `SELECT` hem `ORDER BY` içinde tekrar ediyor; 10 bin ürün için toplam 12,4 sn sürüyor. Satış hareketlerini bir kez `GROUP BY ProductId` ile toplayan alt sorgu + `LEFT JOIN` (veya fatura satırlarından günlük özet tablosu) ile sorgu yüzlerce milisaniyeye iner. Ayrıca rapor, satış fiyatı yerine güncel liste fiyatını kullanıyor (FON-11).

**Öneriler:**
- **PRF-03 (P1):** Kârlılık sorgusunu düzeltin.
- **PRF-04 (P1):** Satış trendini sayfalayın veya özetleyin (günlük toplam, ilk N ürün); yanıt boyutuna üst sınır koyun.
- **PRF-05 (P2):** Dashboard ve hareket listesi için tarihe göre azalan sıralı, gerekli kolonları içeren (covering) bir index; offset yerine anahtar tabanlı (keyset) sayfalama; grafik için günlük özet tablosu.

Ledajans'ın veri hacminde bu uçlar ilk yıllarda kabul edilebilir sürelerde kalır. Ancak kârlılık ve satış trendi veriyle doğrusal büyüdüğü için büyümeden önce düzeltilmeli.

## 6. Blazor Server kapasitesi (Playwright, `tests/ui/specs/07-capacity`)
| Eşzamanlı oturum | Hata / kopma | Dashboard p95 | Blazor bellek |
|---|---|---|---|
| 5 | 0 | 0,85 sn | 346 MB |
| 15 | 0 | 2,8 sn | 353 MB |
| 30 | 0 | 5,9 sn | 354–365 MB |

30 oturumda süreler artıyor, ama makinenin CPU'su %97–99 tarayıcılar tarafından kullanıldı (Blazor %35–38, API ≤%8). **Sunucunun sınırına ulaşılmadı.**

Blazor belleği bir dizi testten sonra 315–365 MB'a çıktı; 512 MB limitle pay dar. Kopan oturumlar 5 dk saklanıyor (en fazla 100). Öneri (PRF-01): Blazor limiti 1 GB.

## 7. Veritabanı boyutu ve Express sınırları
- **Mevcut boyut:** Demo verisi + bu testlerin verisi: 72 MB veri + 72 MB log.
- **Express sınırları:** veritabanı başına 10 GB; tek soket veya 4 çekirdek, hangisi azsa; ~1,4 GB tampon havuzu.
- **Hiç temizlenmeyen tablolar:** `StockMovements`, `AuditLogs`, `Notifications`, `TelegramOutbox` ve süresi dolmuş `RefreshTokens` sürekli büyüyor; `RefreshTokenRepository.DeleteExpiredAsync` hiç çağrılmıyor.
- **Öneri:** Saklama/arşivleme işleri ve veritabanı boyutu alarmı (8 GB'ta uyarı).
