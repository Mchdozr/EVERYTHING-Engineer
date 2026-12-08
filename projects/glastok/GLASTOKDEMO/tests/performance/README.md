# Performans Testleri

> **Uyarı:** Load ve stress testlerini production ortamında çalıştırmayın. Yalnız izole Performance veritabanı ve test hostu kullanın.

## Hazırlık

- Visual Studio Enterprise'ta API ve Blazor projelerini **Release** yapılandırmasıyla, debugger kapalı (`Ctrl+F5`) çalıştırın.
- API varsayılan adresi `http://localhost:5015` olmalıdır.
- Test hesabını shell ortamında `PERF_USERNAME` ve `PERF_PASSWORD` olarak tanımlayın; değerleri komut satırına veya loglara yazmayın.

Performance fixture yalnız iki guard birlikte sağlandığında çalışır:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Performance"
$env:PERFORMANCE_SEED_ENABLED = "true"
$env:PERFORMANCE_PRODUCT_COUNT = "10000"
$env:PERFORMANCE_MOVEMENT_COUNT = "1000000"
$env:PERFORMANCE_NOTIFICATION_COUNT = "100000"
$env:PERFORMANCE_SEED_BATCH_SIZE = "5000"
```

Normal Development ve Production başlangıçları fixture'ı çalıştırmaz. Üretici `PERF-` işaretli veriyi hedef sayıya tamamlar ve tekrar çalıştırılabilir.
`Performance` ortamında kapasite ölçümünü kesmemesi için report/search/global limiter'ları devre dışıdır; Production limitleri değişmez.

Zamanlanmış GitHub workflow'u için `PERF_USERNAME` (`admin`), `PERF_PASSWORD`, `PERF_SA_PASSWORD` ve en az 32 bayt `PERF_JWT_SECRET_KEY` repository secret'larını tanımlayın.
Workflow'un varsayılan `ephemeral-performance` işi Docker SQL Server ve `Performance`
ortamında 1.000.000 hareket üretir; stock-levels, low-stock, profitability, stock-aging
ve sales-trends endpointlerini `load-test.js` ile ölçer. Bu izole fixture unit testlerde
ve production'da üretilmez.

Manuel çalıştırmada `run_external_staging=true`, GitHub `performance-staging`
environment'ındaki `STAGING_BASE_URL`, `STAGING_PERF_USERNAME` ve
`STAGING_PERF_PASSWORD` secret'larını kullanır. `PERF_STAGING_ALLOWED_HOSTS`
virgülle ayrılmış exact hostname allowlist'idir ve boş bırakılamaz. Guard yalnız HTTPS,
allowlist eşleşen DNS hostname kabul eder; IP literal, localhost, URL içi credential ve
production hostlarını reddeder. DNS çözümündeki IPv4/IPv6 private, loopback, link-local,
metadata, unspecified ve multicast adresler de reddedilir. Health kontrolü ve k6
redirect takip etmez; 3xx yanıt başarısızdır. Secret değerleri komut satırına veya artifact'e yazılmaz. Kanıt dosyaları
`performance-results-*` ve `staging-performance-evidence-*` artifact'lerinde 30 gün saklanır.

## k6

`tests/k6/results` klasörünü oluşturduktan sonra:

```powershell
k6 inspect tests/k6/smoke-test.js
k6 inspect tests/k6/load-test.js
k6 inspect tests/k6/stress-test.js
k6 inspect tests/k6/dashboard-test.js
k6 run -e PERF_USERNAME=$env:PERF_USERNAME -e PERF_PASSWORD=$env:PERF_PASSWORD tests/k6/smoke-test.js
k6 run -e PERF_USERNAME=$env:PERF_USERNAME -e PERF_PASSWORD=$env:PERF_PASSWORD tests/k6/dashboard-test.js
```

Load/stress yalnız izole hostta:

```powershell
k6 run -e PERF_USERNAME=$env:PERF_USERNAME -e PERF_PASSWORD=$env:PERF_PASSWORD tests/k6/load-test.js
k6 run -e PERF_USERNAME=$env:PERF_USERNAME -e PERF_PASSWORD=$env:PERF_PASSWORD tests/k6/stress-test.js
```

Kalıcı baseline kapısı:

```powershell
node tests/performance/compare-baseline.mjs tests/performance/baseline.json smoke tests/k6/results/smoke-summary.json
node tests/performance/compare-baseline.mjs tests/performance/baseline.json dashboard tests/k6/results/dashboard-summary.json
```

## Profiling

- Chrome DevTools → Lighthouse: Blazor sayfasını gizli pencerede, cache kapalı ölçün.
- API PID'si için: `dotnet-counters monitor --process-id <PID> System.Runtime Microsoft.AspNetCore.Hosting`
- SQL Server sorgu penceresinde ölçülecek sorgudan önce:

```sql
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
```

Sonuçları aynı Release build, fixture hedefleri ve makine profiliyle karşılaştırın.

## Soak / spike / failure

Bu ortamda k6 ve 1M-hareket fixture'sı yoksa SLO iddiası yok; aşağıdakiler staging `performance-staging` işinde çalıştırılır. Production'a load basılmaz.

| Senaryo | Nasıl | Beklenti (yalnız ölçülünce iddia edilir) |
|---------|--------|-------------------------------------------|
| Soak | `k6 run tests/k6/load-test.js` 20–30 dk, aynı VUs | p95 kayması yok, memory/GC sızıntısı yok (`dotnet-counters`) |
| Spike | `k6 run tests/k6/stress-test.js` | 5xx < eşik, 429 sayısı artabilir (Production limiter açık) |
| Failure | API durdur/başlat, SQL kısa kesinti, Telegram token yok | Blazor circuit reconnect; outbox birikir ve worker toparlar; `/health` 200'e döner |

Alarm (ENABLE_METRICS=true iken `/metrics`, production'da scrape public değil):

- `http.server.request.duration` p95 dashboard/summary ve rapor endpointleri
- `estok.http.429` / `estok.http.5xx` artışı
- `estok.telegram.outbox.pending` sürekli yükseliyorsa worker/Telegram
- `estok.http.circuit_breaks` (Blazor HttpClient)
- `process.runtime.dotnet.gc.heap.size` soak boyunca

Karşılaştırma: `node tests/performance/compare-baseline.mjs ...` — baseline aşımı olmadan yeşil sayılmaz.

