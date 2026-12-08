# 07 — Operasyon ve İş Sürekliliği

Kapsam: kurulum/güncelleme (migration), yedekleme ve geri yükleme, dağıtım (CI/CD), yeniden başlatma davranışı, yapılandırma.
Yedekleme, migration ve yeniden başlatma testleri yerel Docker stack'inde **çalıştırılarak** doğrulandı. Canlı sunucuya erişim yoktu; canlıya ait maddeler repo, workflow geçmişi ve kod üzerinden değerlendirildi.

## 1. Bulgular

| ID | P | Bulgu | Kanıt |
|---|---|---|---|
| OPS-01 | **P0** | **Yedekleme hiç çalışmıyor ama "başarılı" diyor.** `scripts/backup.sh`, `sqlcmd`'yi `-b` bayrağı olmadan çağırıyor. SQL hatası olsa bile çıkış kodu 0, script "Backup successful" yazıyor ve **eski yedekleri temizleme adımına geçiyor**. | Script test SQL Server'ına karşı aynen çalıştırıldı: (1) `Access is denied` → "Backup successful"; (2) izin düzeltilince `BACKUP DATABASE WITH COMPRESSION is not supported on Express Edition` → yine "Backup successful". Klasörde 0 dosya. |
| OPS-02 | **P0** | **SQL Server Express'te sıkıştırmalı yedek desteklenmiyor.** Script `WITH COMPRESSION` kullanıyor; repo'daki varsayılan üretim yapılandırması (`docker-compose.prod.yml`) da Express. Yani bu yapılandırmayla **hiçbir zaman yedek alınamaz**. | Hata 1844. |
| OPS-03 | **P0** | **Yedek klasörüne SQL Server yazamıyor.** `deploy-prod.sh`, `backups` klasörünü root olarak oluşturuyor (`mkdir -p backups`); SQL Server konteyneri ise uid 10001 ile çalışıyor. | Hata 3201 `Operating system error 5 (Access is denied)`. |
| OPS-04 | **P0** | **Yedekler sunucu dışına kopyalanmıyor ve cron elle kuruluyor.** Yedekler aynı diskte duruyor (disk/sunucu kaybında yedek de gider); 7 adet tutuluyor; cron `DEPLOY.md`'de elle eklenmesi istenen bir adım, var olup olmadığını kontrol eden bir mekanizma yok. | `scripts/backup.sh`, `DEPLOY.md` |
| OPS-05 | **P0** | **Otomatik dağıtım migration çalıştırmıyor.** CD'nin kullandığı `deploy-prod.sh`, `ENABLE_AUTO_MIGRATION` varsayılanını `false` yapıyor; `Program.cs:504` bu durumda hem migration'ları hem de `EnsureSchemaUpdatesAsync`'i atlıyor (`:651`'deki "PROD GUARANTEE" yorumu ise tersini söylüyor). Elle çalıştırılan `deploy-plesk.sh` varsayılanı `true`. PR #6'daki 3 yeni migration (yeni kolon `QuantityDelta`, yeni tablo `TelegramOutbox`, index'ler) CD ile canlıya çıkarsa uygulama yeni şemayı arar ve SQL hatası verir. | Kod + workflow incelemesi |
| OPS-06 | **P0** | **Son iki canlı dağıtım başarısız.** 1 ve 2 Eylül'deki dağıtımlar "exit code 1" ile bitmiş; son başarılı dağıtım 31 Ağustos. Workflow `git pull` adımında hataya toleranssız; Plesk script'leri (`plesk-fix-sql-ram.sh` vb.) izlenen `docker-compose.plesk.yml` dosyasını sunucuda değiştirdiği için çalışma kopyası kirli kalıyor. En güçlü şüphe bu, ancak loglara erişilemedi. | GitHub Actions geçmişi |
| OPS-07 | **P0** | **Canlı veritabanı Azure SQL Edge 1.0.7 (Developer).** Microsoft ürünü 30 Eylül 2025'te emekliye ayırdı, güvenlik yaması almıyor; Developer lisansı da üretimde kullanılamaz. Demo için bilinçli seçilmiş (Plesk'te SQL 2022 %100 CPU sorunu), ama **müşteri verisi için kabul edilemez**. Ayrıca SQL Edge imajında `sqlcmd` yok; sağlık kontrolü kapalı. | `docker-compose.plesk.yml:16-24` |
| OPS-08 | P2 | **Bu dalda boş veritabanına kurulum testi geçti** (KUR-01 düzeltmesiyle): 13 migration + demo veri, API 15 sn'de sağlıklı. Ancak `main`'de kurulum hâlâ çöküyor. | Test stack |
| OPS-09 | P2 | **Development dışında localhost origin'leri silindiği için en az bir gerçek CORS origin'i tanımlanmadan API başlamıyor.** Güvenlik açısından doğru bir davranış, fakat yeni firma kurulumunda dokümante edilmeli. | Test sırasında görüldü |
| OPS-10 | P1 | **`.dockerignore` yok.** Sunucuda imaj build edilirken `.env`, `backups/*.bak`, yerel `bin/obj` klasörleri build context'e giriyor. Yerelde derlenmiş `obj` klasörleri, imaj içindeki restore çıktısını bozabilir. | Repo |
| OPS-11 | P2 | **Kök `.gitignore` yeni dosya ve klasörleri sessizce yok sayıyor.** `GLASTOKDEMO/*` kuralı, beyaz listede olmayan her yeni dosyayı/klasörü yutuyor. `AGENTS.md`'nin bahsettiği `PLESK-HANDOFF.md` muhtemelen bu yüzden hiç commit'lenmemiş. Bu çalışmada `test-raporlari/` beyaz listeye eklendi. | `.gitignore:6` |
| OPS-12 | P1 | **İmajlar canlı sunucuda derleniyor.** CI'da test edilen commit yerine sunucudaki `git pull` sonucu derleniyor; dağıtım sonrası sağlık kontrolü ve geri dönüş (rollback) imajı yok. | `deploy-production.yml` |
| OPS-13 | P2 | **Telegram token'ı loglanıyor olabilir (doğrulanmadı).** Token URL'nin içinde (`/bot{token}/...`), varsayılan log seviyesi `Information`; HttpClient istek loglarında token'ın görünmesi muhtemel. | `TelegramService.cs:82,114`, `appsettings.json:54` |
| OPS-14 | **P0** | **Admin şifresi her yeniden başlatmada sıfırlanıyor.** Admin arayüzden şifresini değiştirdi (200), yeni şifre çalıştı (200). API yeniden başlatılınca yeni şifre **401**, `.env`'deki `ADMIN_PASSWORD` **200**. Müşterinin değiştirdiği şifre her deploy'da kayboluyor ve `.env`'i tutan taraf her zaman admin'e girebiliyor. | Çalıştırıldı; `AdminInitializationService.cs:40-48` |
| OPS-15 | **P0** | **İlk migration sabit hash'li admin hesabı oluşturuyor.** `admin` hesabı sabit bir BCrypt hash'iyle ekleniyor. `ADMIN_PASSWORD` verilmezse git geçmişindeki eski şifre geçerli kalıyor. | `…_InitialCreate.cs:171-174` |
| OPS-16 | **P0** | **Üretim yapılandırmasında yıkıcı anahtarlar var.** `FORCE_DEMO_RESEED` üretim compose'unda tanımlı ve admin dışındaki tüm iş verisini siliyor (değer `.env`'de kalırsa her açılışta). `plesk-recover.sh` yedek almadan DB volume'ünü siliyor ve `AGENTS.md` bunu sorun giderme için öneriyor. | `docker-compose.prod.yml:54-55`, `DemoDataSeeder.cs:75-100`, `scripts/plesk-recover.sh:12` |
| OPS-17 | P1 | **.NET 8 desteği 10 Kasım 2026'da bitiyor.** Microsoft/EF/JWT paketleri 8.0.0'a sabit; CI'da güvenlik açığı taraması yok. | csproj dosyaları, `dotnet-ci.yml` |
| OPS-18 | P1 | **Login kilidi bellekte tutuluyor.** Kilitli kullanıcı (429) API yeniden başlatılınca hemen giriş yapabildi (200). Kilit her deploy'da sıfırlanıyor ve birden fazla API kopyası arasında paylaşılmıyor. | Çalıştırıldı |
| OPS-19 | P2 | **Ekibin performans fikstürü çalışmıyor.** `PerformanceDataSeeder` ilk SQL'de çöküyor: `Products` adlı CTE kendi tablosuna referans veriyor ("Recursive common table expression…"). README ve baseline'daki performans ölçüm altyapısı bu hâliyle kullanılamıyor. Bu çalışmadaki büyük veri testi aynı mantıkla, CTE yeniden adlandırılarak yapıldı. | `EstokDemo.API/Services/PerformanceDataSeeder.cs:248` |
| OPS-20 | P1 | **Log ve izleme altyapısı yok.** Log rotasyonu (`logging:`), yapılandırılmış/merkezî log, 5xx/disk/yedek alarmı yok. `/metrics` kimliksiz açılıyor, trace exporter yok. | Compose dosyaları, `ObservabilityExtensions.cs` |
| OPS-21 | P2 | **Sürüm takibi yok.** Uygulamada sürüm numarası, git tag ve CHANGELOG yok; destekte "hangi sürüm çalışıyor" sorusunun cevabı yok. | `git tag` boş |

**Yeniden başlatma testi (özet):**

| Kontrol | Sonuç |
|---|---|
| API'nin yeniden sağlıklı olması | 3 sn |
| Refresh token'lar (DB'de tutuluyor) | Geçerli kaldı (200) ✅ |
| Admin şifresi | `.env` değerine döndü ❌ (OPS-14) |
| Login kilidi | Sıfırlandı ⚠️ (OPS-18) |

## 2. Doğru yedekleme / geri yükleme prosedürü (test edildi)

Aşağıdaki komutlar test ortamında çalıştırıldı:

```sql
BACKUP DATABASE EstokDemo TO DISK='/var/opt/mssql/backup/x.bak' WITH FORMAT, INIT, CHECKSUM;   -- 0,22 sn, 11,8 MB
RESTORE VERIFYONLY FROM DISK='/var/opt/mssql/backup/x.bak' WITH CHECKSUM;                       -- "The backup set on file 1 is valid."
RESTORE DATABASE EstokDemo_DR FROM DISK='...' WITH MOVE ..., REPLACE;                           -- 0,8 sn
```

Ürün, hareket ve fatura sayıları orijinal veritabanıyla birebir eşleşti (1.350 / 1.377 / 370).

**Önerilen `backup.sh` düzeltmeleri:**
- `sqlcmd -b` ekleyin; `COMPRESSION`'ı kaldırın (veya edition'a göre koşullu kullanın).
- `CHECKSUM` + `RESTORE VERIFYONLY` ekleyin.
- Yedek klasörünün sahipliği `10001:0` olsun.
- Yedekler sunucu dışına kopyalansın: S3 uyumlu depo (Backblaze/Wasabi/Hetzner Storage Box) + `rclone`, şifreli.
- Saklama süresi en az 14 günlük + 3 aylık olsun.
- Başarısız yedekte Telegram/e-posta uyarısı gönderilsin.
- Cron kurulumu bir script ile yapılsın ve kontrol edilsin.
- **Ayda bir geri yükleme tatbikatı** yapılsın: otomatik restore + kayıt sayısı karşılaştırması.

## 3. Dağıtım ve güncelleme önerileri
1. **Migration'ı açık ve izlenebilir bir dağıtım adımı yapın.** Sırası: yedek al → `dotnet ef migrations bundle` (veya `ENABLE_AUTO_MIGRATION=true` ile tek seferlik bir konteyner) → uygulamayı başlat. `Program.cs:650-652`'deki yanıltıcı yorumu düzeltin.
2. **CI'da test edilen commit'i dağıtın.** Workflow `github.event.workflow_run.head_sha` ile `git fetch` + `checkout` yapsın; çalışma kopyası kirliyse hangi dosyanın değiştiğini yazarak dursun. Plesk script'leri izlenen dosyaları değiştirmesin (override'ları ayrı, izlenmeyen bir dosyaya yazsın).
3. **Dağıtım sonrası sağlık kontrolü ekleyin.** `curl /health`, başarısızsa önceki imaja dönülsün. Uzun vadede imajı CI'da derleyip bir registry'ye (GHCR) gönderin; sunucu sadece `pull` etsin.
4. **Canlı veritabanını değiştirin.** SQL Edge yerine SQL Server 2022 Express (≤10 GB, ücretsiz; bellek limiti `MSSQL_MEMORY_LIMIT_MB` ile) veya ihtiyaç büyürse Standard kullanılsın. Express'in 10 GB sınırı için bkz. [04](04-PERFORMANS-VE-SINIRLAR.md).
5. `.dockerignore` ekleyin (`**/bin`, `**/obj`, `.env*`, `backups/`, `TestResults*`, `tests/**/node_modules`).
