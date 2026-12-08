# LinkedInJobBot — Devam Raporu

Son güncelleme: 17 Temmuz 2026

## Mevcut Durum

- Çözüm derleniyor: `dotnet build` sonucu **0 hata, 0 uyarı**.
- Playwright ile LinkedIn oturumu, ilan arama ve Easy Apply modalı çalışıyor.
- Güncel kodla güvenli `selftest` geçti: 7 ilan bulundu, CV yüklendi, gönderim
  öncesi son adıma ulaşıldı ve 0 hata alındı.
- Verilen CV her başvuruda dosya seçiciyle yükleniyor:
  `C:\Users\kacma\OneDrive\Masaüstü\CV\Mucahid-Ozer-CV(ENG).pdf`
- Son canlı testte uygun olmayan ilanlara başvuru yapılmadı. Henüz gerçek ve doğrulanmış
  bir `Applied` sonucu alınmadı.
- İlan detay zenginleştirme kodu derleniyor ve güvenli tarayıcı akışında hata üretmedi;
  gerçek `livecheck` ile uygun ilan bulma doğrulaması hâlâ bekliyor.

## Tamamlananlar

- .NET 8 solution:
  - `LinkedInJobBot.Core`
  - `LinkedInJobBot.LinkedIn`
  - `LinkedInJobBot.Worker`
  - `LinkedInJobBot.Web`
- PDF CV ayrıştırma ve telefon numarası düzeltmesi (`<PHONE>`).
- Playwright persistent profil ve manuel LinkedIn oturumu.
- Türkçe LinkedIn arayüzü desteği.
- Klasik Easy Apply, yeni hash sınıflı SDUI sihirbazı ve tek sayfalık modal desteği.
- Telefon, e-posta, GPA, deneyim yılı, maaş, İngilizce seviyesi ve radio soruları.
- Ayarlar:
  - İngilizce: `Professional working proficiency`
  - GPA: `3.15`
  - Deneyim: `3`
  - Net aylık maaş: `90000 TL`
- CV yükleme doğrulaması.
- `DryRun` sonuçlarının başvurulmuş ilanlara yanlış kaydedilmesi düzeltildi.
- Submit sonrası başarı metni doğrulanmadan `Applied` sonucu üretilmiyor.
- Senior/Lead/Principal/Director ilanları eleniyor.
- `.NET`, `C#`, `Blazor` veya `ASP.NET` zorunlu teknoloji filtresi.
- 30 günlük ilan araması ve anahtar kelime başına 3 sayfa tarama.
- İlan kartında detay olmadığında üst adayların gerçek ilan sayfasını açıp açıklama
  zenginleştirme eklendi.
- Güvenli test modu:

  ```powershell
  .\src\LinkedInJobBot.Worker\bin\Debug\net8.0\LinkedInJobBot.Worker.exe selftest
  ```

- En fazla bir gerçek başvuru modu:

  ```powershell
  .\src\LinkedInJobBot.Worker\bin\Debug\net8.0\LinkedInJobBot.Worker.exe livecheck
  ```

## Sıradaki İşler

1. En son ilan açıklaması zenginleştirmesiyle `selftest` çalıştır.
2. `livecheck` çalıştır ve tam olarak bir uygun ilanda şu kanıtları gör:
   - CV yükleme logu
   - tüm form adımlarının tamamlanması
   - LinkedIn başarı mesajı
   - `Sonuç: Applied`
3. İlan açıklaması seçicisini `main` metni yerine daha dar LinkedIn description
   container seçicileriyle güçlendir.
4. Bilinmeyen zorunlu sorularda tahmin yapmak yerine ilanı güvenli biçimde atlayan
   soru-cevap politikası ekle.
5. xUnit test projesi ekle:
   - CV telefon ayrıştırma
   - job matcher filtreleri
   - DryRun kayıt davranışı
   - zamanlayıcı
6. Web ayar ekranına `RequiredKeywords`, `SearchPages` ve `JobAgeSeconds` alanlarını ekle.
7. Uzun çalışan taramalar için iptal, ilerleme ve retry/backoff iyileştirmesi yap.

## Diğer Bilgisayarda Devam

```powershell
git clone <repo-url>
cd LinkedInJobBot
dotnet restore
dotnet build
powershell -ExecutionPolicy Bypass -File .\install-browsers.ps1
```

Ardından:

1. CV dosyasını aynı yola kopyala veya Worker/Web `appsettings.json` içindeki
   `CvPath` değerini değiştir.
2. `data/browser-profile` Git'e eklenmez. Yeni bilgisayarda Web UI içindeki
   `/login-setup` sayfasından LinkedIn'e tekrar giriş yap.
3. Önce `selftest`, sonra yalnızca sonuç temizse `livecheck` çalıştır.

## Önemli Notlar

- `data/`, tarayıcı oturumu, loglar ve ekran görüntüleri Git'e gönderilmez.
- CV dosyasının kendisi repoda değildir; yalnızca yerel dosya yolu ayarlıdır.
- LinkedIn otomasyonu hesap kısıtlaması riski taşır. Günlük limit ve gecikmeler düşük
  tutulmalı, CAPTCHA/checkpoint görülürse otomasyon durdurulmalıdır.
