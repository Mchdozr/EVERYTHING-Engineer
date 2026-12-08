# LinkedIn Job Bot

CV'nize uygun LinkedIn ilanlarını günlük tarayıp Easy Apply ile başvuran .NET uygulaması.

> Güncel geliştirme durumu ve diğer bilgisayarda devam adımları:
> [PROJECT_STATUS.md](PROJECT_STATUS.md)

## Proje Yapısı

- `LinkedInJobBot.Web` — Blazor + MudBlazor dashboard
- `LinkedInJobBot.Worker` — Günlük zamanlanmış arka plan servisi
- `LinkedInJobBot.LinkedIn` — Playwright otomasyonu
- `LinkedInJobBot.Core` — CV parser, eşleştirme, log

## Kurulum

```powershell
cd C:\Users\kacma\Projects\LinkedInJobBot
dotnet build
powershell -ExecutionPolicy Bypass -File .\install-browsers.ps1
```

## Kullanım

1. **Web UI** (Visual Studio'dan `LinkedInJobBot.Web` başlat):
   - `/login-setup` → LinkedIn'e manuel giriş
   - Dashboard → "Şimdi Tara & Başvur"
   - Ayarlar → CV yolu, anahtar kelimeler, DryRun

2. **Worker** (7/24 günlük tarama):
   ```powershell
   dotnet run --project src/LinkedInJobBot.Worker
   ```

3. **Güvenli uçtan uca test** (submit yapılmaz):
   ```powershell
   .\src\LinkedInJobBot.Worker\bin\Debug\net8.0\LinkedInJobBot.Worker.exe selftest
   ```

4. **Tek gerçek başvuru testi**:
   ```powershell
   .\src\LinkedInJobBot.Worker\bin\Debug\net8.0\LinkedInJobBot.Worker.exe livecheck
   ```

## Önemli Ayarlar

| Ayar | Açıklama |
|------|----------|
| `DryRun` | `true` = simülasyon, `false` = gerçek başvuru |
| `MinMatchScore` | CV eşleşme eşiği (0.35 önerilir) |
| `MaxApplicationsPerDay` | Günlük limit (25 önerilir) |
| `SearchPages` | Anahtar kelime başına taranacak sonuç sayfası |
| `JobAgeSeconds` | İlan yaş filtresi (varsayılan 30 gün) |
| `RequiredKeywords` | İlanda bulunması zorunlu teknoloji kelimeleri |

## Uyarı

LinkedIn otomasyonu Kullanım Şartları'na aykırı olabilir. Hesap kısıtlaması riski vardır. İlk testleri mutlaka `DryRun: true` ile yapın.
