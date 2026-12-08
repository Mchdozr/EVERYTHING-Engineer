# 01 — Kapsam, Test Ortamı ve Yöntem

## Amaç
Uygulamayı **Ledajans**'ın canlı kullanımına ve **farklı firmalara satışa** hazırlamak:
- sınırlarını ölçmek;
- eşzamanlı işlemlerde verinin nasıl davrandığını göstermek;
- hataları bulmak;
- profesyonel teslim için gereken iyileştirmeleri önceliklendirmek.

e-Fatura entegrasyonu **kapsam dışıdır**.

## Test edilen sürüm
- Dal: `claude/pricing-strategy-Q3nNv`
  - en son çalışma: PR #10 (Excel/PDF içe aktarma), PR #11 (açılır kutu);
  - üzerine PR #9 (migration düzeltmesi) eklendi.
  - Test edilen commit: `1585105`.
- `main` (`04bb5bb`) ile fark: yukarıdaki PR'lar. `main`'de KUR-01 (boş veritabanına kurulum çöküyor) hâlâ var.

## Ortam
Üretimdeki bellek limitleri birebir uygulandı (`docker-compose.plesk.yml`).

| Bileşen | Sürüm / ayar |
|---|---|
| Sunucu | 4 vCPU, 15 GB RAM, Ubuntu 24.04, Docker 29 |
| Veritabanı | SQL Server 2022 Express (16.0.4295.3), konteyner 2 GB, `MSSQL_MEMORY_LIMIT_MB=1536` |
| API | `dotnet publish -c Release`, `aspnet:8.0` imajı, non-root (uid 1654), 768 MB |
| Blazor | Aynı şekilde, 512 MB |
| Ortam | Fonksiyonel/eşzamanlılık/güvenlik: `Performance` (rate limit kapalı). Rate limit ve başlık ölçümleri: `Production` |
| Veri | Uygulamanın kendi demo tohumu (134 ledarabul ürünü, 480 sipariş, 1.227 hareket) + testlerin ürettiği veri. Büyük veri testi için ayrı veritabanında uygulamanın `PerformanceDataSeeder`'ı |

> Canlı demo sunucusuna (`demo.glastok.com`) bu ortamdan erişim yoktu ve **hiçbir test canlıya karşı çalıştırılmadı.**

## Yöntem

| Katman | Araç | Dosyalar |
|---|---|---|
| Birim testleri (mevcut) | xUnit — `dotnet test` | 506 test, **506 geçti**, 56 sn |
| API uçtan uca (yeni) | Node 22 `node:test`, bağımlılıksız | `tests/e2e/01..05-*.test.mjs` |
| Eşzamanlılık (yeni) | Aynı kayda N paralel istek + değişmez (invariant) kontrolleri | `tests/e2e/03-concurrency.test.mjs` |
| Yük / kapasite (yeni) | k6 (`grafana/k6:0.54.0`), kademeli eşzamanlı kullanıcı | `tests/k6/capacity-test.js` |
| Arayüz (yeni) | Playwright + Chromium | `tests/ui/` |
| Operasyon | Repo script'leri test ortamında aynen çalıştırıldı (`backup.sh`), restore tatbikatı, yeniden başlatma | — |
| Statik inceleme | Kaynak kod, git geçmişi, CI/CD workflow geçmişi | — |

Her bulgu tekrar üretilebilir bir test veya komutla desteklenir. Ölçümler `E2E_RESULTS_DIR/e2e-evidence.jsonl` dosyasına yazılır.

**Önem:** P0 = Ledajans canlıya geçmeden önce düzeltilmeli · P1 = canlıdan sonraki ilk haftalarda / ikinci müşteriden önce · P2 = iyileştirme. **Effort:** S / M / L (gün tahmini verilmez). Tüm bulgular: [00-DENETIM-RAPORU.md §2](00-DENETIM-RAPORU.md#2-bulgu-tablosu).

## Testleri yeniden çalıştırma

```bash
# 1) İzole stack (örnek): SQL Server 2022 Express + API (Performance) + Blazor
#    Gerekli API değişkenleri için bkz. tests/e2e/README.md

# 2) API uçtan uca testleri
cd GLASTOKDEMO/tests/e2e
E2E_ADMIN_PASSWORD=... node --test --test-concurrency=1

# 3) Kapasite testi
k6 run -e BASE_URL=http://localhost:5015 -e PERF_USERNAME=admin -e PERF_PASSWORD=... \
       -e STEPS=10,25,50,100 GLASTOKDEMO/tests/k6/capacity-test.js

# 4) Arayüz testleri
cd GLASTOKDEMO/tests/ui && npm ci && E2E_ADMIN_PASSWORD=... npm test
```
