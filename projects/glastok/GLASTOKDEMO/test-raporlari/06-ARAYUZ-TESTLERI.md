# 06 — Arayüz (Blazor) Testleri

**Araç:** Playwright 1.56.1 + Chromium (headless).
**Test projesi:** `tests/ui/`. Nasıl çalıştırılacağı `tests/ui/README.md`'de.
**Ortam:** Yerel izole stack; UI `Production`, API `Performance`, 512 MB Blazor limiti.

**Sonuç:** 70 test, **57 geçti, 13 başarısız**. Başarısızların hepsi uygulama hatası, test sorunu yok.

| Test dosyası | Kapsam | Test | Geçti | Kaldı |
|---|---|---|---|---|
| `01-login` | Anonim yönlendirme, giriş, yanlış şifre, çıkış + refresh token | 6 | 3 | 3 |
| `02-page-smoke` | 44 rota (admin), 17 menü linki, bilinmeyen URL | 46 | 44 | 2 |
| `03-workflows` | Ürün oluştur, stok girişi, Hızlı Satış, sipariş → fatura → PDF, Excel içe aktarma | 5 | 3 | 2 |
| `04-roles` | Satış / Depo rolleri: menü, butonlar, doğrudan URL, API | 2 | 1 | 1 |
| `05-mobile` | 375×812: giriş, dashboard, ürünler, Hızlı Satış, hamburger menü | 4 | 2 | 2 |
| `06-session` | 150 sn boşta + yenileme, kopyalanmış sekme, yeni sekme, bir sekmede çıkış | 2 | 2 | 0 |
| `07-capacity` | 5 / 15 / 30 eşzamanlı oturum | 1 | 1 | 0 |
| `08-a11y` | Etiketler, alt metin, erişilebilir adlar | 4 | 1 | 3 |

## 1. Sağlam olanlar
- **Admin sayfaları:** 44 rotanın ve 17 menü linkinin hepsi konsol hatası, 4xx/5xx veya devre hatası olmadan açılıyor. İçeriğin hazır olma süresi soğuk açılışta 178–374 ms (medyan 231), sıcak açılışta 134–196 ms.
- **Ana akışlar sorunsuz:**
  - ürün oluşturma: boş form doğrulama mesajları Türkçe, kod/barkod/ad ile bulunuyor;
  - stok girişi: onay penceresi "Mevcut 0 → Yeni 10" gösteriyor;
  - Hızlı Satış: barkod okutma miktarı +1 artırıyor;
  - sipariş → onay → faturala → kes → PDF (79 KB);
  - Excel şablonu indir/yükle.
- **Oturum:** 150 sn boşta kalma, sayfa yenileme ve kopyalanan sekme oturumu düşürmüyor; bağlantı kopma (reconnect) gözlenmedi.
- **Rol bazlı menü ve butonlar** şablonlara uygun. Admin sayfaları Satış/Depo kullanıcılarına "Admin yetkisi gerekiyor" diyor.
- **Kapasite:**
  - 5 / 15 / 30 eşzamanlı oturumda hata, kopma veya yeniden bağlanma yok.
  - Blazor belleği 346 → 354 MB (limit 512 MB).
  - 30 oturumda sayfa p95 ≈ 6 sn, ama darboğaz test makinesi: sunucunun %97–99 CPU'sunu tarayıcılar kullandı; Blazor %35–38, API ≤%8. Sunucunun gerçek sınırına ulaşılmadı.

## 2. Hatalar

| ID | P | Hata | Kaynak (muhtemel) |
|---|---|---|---|
| UI-01 | **P0** | **Mobilde/tablette menü kullanılamıyor.** 1024 px altında arka plan katmanı (z-index 1040) menünün (30/1030) üstünde kalıyor; linke dokununca sadece menü kapanıyor. Telefondan menüyle gezinmek imkânsız. | `wwwroot/css/main-layout.css`, `MainLayout.razor.css`, `glasstock-design-system.css` (~3425–3470) |
| UI-02 | **P0** | **Hızlı Satış stok aşımında yanıltıcı hata veriyor ve taslak bırakıyor.** Ödemeden önce stok kontrolü yok. Kullanıcı "Sunucuya ulaşılamadı. Bağlantınızı kontrol edin…" görüyor (gerçek neden: yetersiz stok). Her deneme numarası atanmış bir taslak bırakıyor (FTR-2026-00053/56/59), kesilen faturalarda numara boşlukları oluşuyor. | `QuickSale.razor` `CompleteSale`, `ApiService.IssueInvoiceAsync`, `UiErrorHelper` |
| UI-03 | **P0** | **Yanlış şifrede hiçbir mesaj çıkmıyor.** Form sıfırlanıyor, kullanıcı adı siliniyor (5/5). API doğru 401 metnini döndürüyor. | `Services/AuthorizationMessageHandler.cs`: login 401'i "oturum süresi doldu" gibi işleyip çıkış yaptırıyor, `Login` bileşeni yeniden oluşuyor |
| UI-04 | P1 | **Yetkisiz kullanıcıda sayfa çöküyor.** Satış kullanıcısı `/stock-movements/new` açınca sonsuz spinner görünüyor, devre çöküyor (`EditForm requires ... EditContext`). Hata çubuğu da görünmüyor. | `StockMovementEdit.razor` (yetki yoksa `EditContext` oluşturulmadan render) |
| UI-05 | P1 | **Arayüzden çıkış sunucudaki refresh token'ı iptal etmiyor.** Çıkıştan sonra refresh hâlâ 200; diğer sekmeler açık kalıyor. API'nin logout ucu doğru çalışıyor, ama UI onu hiç çağırmıyor. | `Services/AuthService.cs` `LogoutAsync()` |
| UI-06 | P1 | **Hata çubuğu her zaman görünüyor.** "Beklenmeyen bir hata oluştu. Yenile" çubuğu login, şifremi unuttum ve hata sayfalarında hep render ediliyor (mobilde 25 px kaydırınca görünür). | `EmptyLayout.razor`; gizleyen CSS sadece MainLayout'ta |
| UI-07 | **P0** | **API'nin 4xx hataları her yerde "Sunucuya ulaşılamadı" olarak gösteriliyor.** API'nin anlamlı Türkçe mesajı ("Yetersiz stok", "Fatura bulunamadı") kullanıcıya hiç ulaşmıyor. `/invoices/999999999` hata altında boş bir "yeni fatura" formu açıyor. | `ApiService.cs` (`EnsureSuccessStatusCode` mesajı atıyor), `UiErrorHelper.IndicatesNetworkOrTransport`, `InvoiceDetail.razor` |
| UI-08 | P2 | **Erişilebilirlik eksikleri.** Form etiketleri inputlara bağlı değil; açılır kutuların ve hata çubuğu kapatma butonunun erişilebilir adı yok. | `FormField.razor`, `SearchableSelect.razor` |
| UI-09 | P2 | **Bilinmeyen URL boş beyaz sayfa açıyor** (404, gövde boş). | `Program.cs` status-code sayfası yok |
| UI-10 | P2 | **Hızlı Satış barkod alanı ürün kodunu bulamıyor.** Alan "kod yazıp Enter" diyor ama sadece barkod arıyor. | `GET /api/products/barcode/{code}` |
| UI-11 | P2 | **"PDF hazır." mesajı yanlış zamanda çıkıyor.** Kaydet penceresi iptal edilse bile gösteriliyor. | `wwwroot/js/auth.js`, `InvoiceDetail.razor` |
| UI-12 | P2 | **Yetki reddi "Beklenmeyen bir hata oluştu" olarak görünüyor** (Müşteriler / e-Fatura sayfaları). | `Customers.razor` L11–17 |
| UI-13 | P2 | **Yetkili kullanıcıya bir an "yetkiniz yok" görünüyor.** `/sales-orders` açılırken ~30–100 ms bu mesaj beliriyor. | `SalesOrders.razor` (yetki bayrağı varsayılan `false`) |
| UI-14 | P2 | **Mobil dashboard ekrandan geniş.** Sayfa 20 px taşıyor, tablolar yatay kaydırma istiyor. | `Home.razor` / `home-page.css` |
| UI-15 | P2 | **Login sayfasındaki ana başlık görünmüyor** (metin rengi = arka plan rengi). | `login-page.css` |
| UI-16 | P2 | **Barkod ikonu girilen ilk haneyi kapatıyor.** | `ProductEdit.razor.css` (`::deep` eksik) |
| UI-17 | P2 | **Binlik ayırıcı İngilizce.** Dashboard sayıları "1,355" gösteriyor (Türkçede ondalık gibi okunur). Konteyner kültürü invariant. | `Home.razor`, `WarehouseMovementChart.razor` (`ToString("N0")`) |
| UI-18 | P2 | **İçe aktarma tamamen başarısız olsa da yeşil "0 ürün eklendi." toast'ı çıkıyor.** | `ProductFileImport.razor` |
| UI-19 | P2 | **Üst üste binen toast'lar Hızlı Satış'ta "Satışı Tamamla" butonunu kapatıyor.** | `toast-host.css` |
| UI-20 | P2 | **Menü düzenlemede sürükle-bırak çalışmıyor.** Script `.settings-menu-item` arıyor, satırlarda `settings-menu-row` var. | `wwwroot/js/sidebar.js:367` |
| UI-21 | P1 | **Arayüzde eksik ekranlar.** Depolar arası transfer ekranı yok (API destekliyor); stok sayım ekranı yok. Çok depolu Ledajans için transfer ekranı gerekli. | `StockMovementEdit.razor` hareket tipleri |

## 3. Rol testi özeti
| | Satış | Depo |
|---|---|---|
| Menü | Ana Sayfa, Ürünler, Kategoriler, Depolar, Müşteriler, Siparişler, Hızlı Satış, Faturalar, Stok Hareketleri, Stok Raporu, Ayarlar | Ana Sayfa, Ürünler, Kategoriler, Depolar, Siparişler, Stok Hareketleri, Stok Raporu, Ayarlar |
| Sipariş | Oluştur, iptal, faturala; **onay butonu yok** (rol şablonu gereği; Kıdemli Satış'ta da yok, bkz. GÜV-04) | Sadece görüntüleme |
| Stok hareketi | Liste; `/stock-movements/new` **çöküyor** (UI-04) | Yeni hareket ✔ |
| Admin sayfaları | "Admin yetkisi gerekiyor" ✔ | aynı ✔ |

## 4. Mobil (375×812)
- **Giriş:** Hata çubuğu görünüyor (UI-06).
- **Dashboard:** Yatay taşma var (UI-14).
- **Ürünler:** Kart görünümüne geçiyor ✔.
- **Hızlı Satış:** Sabit alt çubuk ve toplam düzgün ✔.
- **Hamburger menü:** Kullanılamıyor (UI-01).

## 5. Test edilemeyenler
- Gerçek "Farklı kaydet" penceresi (headless'ta mümkün değil; yedek blob indirme yolu doğrulandı).
- Chromium dışı tarayıcılar ve gerçek iOS/Android cihazlar.
- Token süresinin dolması (120 dk).
- 5 hatalı denemeden sonraki kilit ekranı.
- Koyu tema ve EN/DE dilleri.
