using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Services;

/// <summary>
/// GÜV-17 (KVKK saklama/imha): kişisel veri içeren yardımcı kayıtların süresi dolanları silinir.
/// Süreler gün cinsinden "DataRetention" bölümünden okunur; 0 = süresiz sakla. İş kayıtları
/// (fatura, sipariş, stok hareketi) yasal saklama yükümlülüğü nedeniyle burada silinmez.
/// </summary>
public sealed record DataRetentionOptions
{
    public bool Enabled { get; init; } = true;
    /// <summary>Süresi dolmuş/iptal edilmiş oturum (refresh) token'ları: IP adresleri içerir.</summary>
    public int RefreshTokenDays { get; init; } = 30;
    /// <summary>Gönderilmiş/başarısız Telegram kuyruğu mesajları.</summary>
    public int TelegramOutboxDays { get; init; } = 30;
    /// <summary>Uygulama içi bildirimler (okunma kayıtlarıyla birlikte).</summary>
    public int NotificationDays { get; init; } = 180;
    /// <summary>Denetim kaydı: kullanıcı adı ve IP içerir.</summary>
    public int AuditLogDays { get; init; } = 730;
    /// <summary>Giriş denemesi sayaçları (kilit süresi dolanlar).</summary>
    public int LoginAttemptDays { get; init; } = 1;
    /// <summary>Hızlı satış tekrar koruması anahtarları.</summary>
    public int IdempotencyDays { get; init; } = 1;

    public static DataRetentionOptions From(IConfiguration configuration) =>
        configuration.GetSection("DataRetention").Get<DataRetentionOptions>() ?? new DataRetentionOptions();
}

public sealed class DataRetentionService
{
    private const int BatchSize = 5000;

    private readonly ApplicationDbContext _context;
    private readonly DataRetentionOptions _options;
    private readonly ILogger<DataRetentionService> _logger;

    public DataRetentionService(ApplicationDbContext context, DataRetentionOptions options, ILogger<DataRetentionService> logger)
    {
        _context = context;
        _options = options;
        _logger = logger;
    }

    /// <summary>Tek tur temizlik; tablo başına silinen satır sayısını döner.</summary>
    public async Task<IReadOnlyDictionary<string, int>> RunOnceAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var deleted = new Dictionary<string, int>();
        if (!_options.Enabled)
            return deleted;

        if (Cutoff(_options.RefreshTokenDays, utcNow) is { } tokenCutoff)
        {
            deleted["RefreshTokens"] = await DeleteAsync(
                _context.RefreshTokens.Where(t => t.ExpiresAt < tokenCutoff || t.RevokedAt < tokenCutoff),
                cancellationToken);
        }

        if (Cutoff(_options.TelegramOutboxDays, utcNow) is { } outboxCutoff)
        {
            deleted["TelegramOutbox"] = await DeleteAsync(
                _context.TelegramOutbox.Where(m =>
                    (m.Status == TelegramOutboxStatus.Sent || m.Status == TelegramOutboxStatus.Failed)
                    && m.CreatedAt < outboxCutoff),
                cancellationToken);
        }

        if (Cutoff(_options.NotificationDays, utcNow) is { } notificationCutoff)
        {
            // Okunma kayıtları FK ON DELETE CASCADE ile birlikte silinir.
            deleted["Notifications"] = await DeleteAsync(
                _context.Notifications.Where(n => n.CreatedAt < notificationCutoff),
                cancellationToken);
        }

        if (Cutoff(_options.AuditLogDays, utcNow) is { } auditCutoff)
        {
            deleted["AuditLogs"] = await DeleteAsync(
                _context.AuditLogs.Where(a => a.Timestamp < auditCutoff),
                cancellationToken);
        }

        if (Cutoff(_options.LoginAttemptDays, utcNow) is { } attemptCutoff)
        {
            deleted["LoginAttempts"] = await DeleteAsync(
                _context.LoginAttempts.Where(a => a.LastFailureAt < attemptCutoff
                    && (a.LockedUntil == null || a.LockedUntil < utcNow)),
                cancellationToken);
        }

        if (Cutoff(_options.IdempotencyDays, utcNow) is { } idempotencyCutoff)
        {
            deleted["IdempotencyRecords"] = await DeleteAsync(
                _context.IdempotencyRecords.Where(r => r.CreatedAt < idempotencyCutoff),
                cancellationToken);
        }

        var total = deleted.Values.Sum();
        if (total > 0)
        {
            _logger.LogInformation("Saklama süresi dolan kayıtlar silindi: {Deleted}",
                string.Join(", ", deleted.Where(d => d.Value > 0).Select(d => $"{d.Key}={d.Value}")));
        }

        return deleted;
    }

    private static DateTime? Cutoff(int days, DateTime utcNow) => days > 0 ? utcNow.AddDays(-days) : null;

    // Uzun kilitlerden kaçınmak için küçük partiler.
    private static async Task<int> DeleteAsync<T>(IQueryable<T> query, CancellationToken cancellationToken)
        where T : class
    {
        var total = 0;
        while (true)
        {
            var deleted = await query.Take(BatchSize).ExecuteDeleteAsync(cancellationToken);
            total += deleted;
            if (deleted < BatchSize)
                return total;
        }
    }
}

/// <summary>Saklama/imha işini günde dört kez çalıştırır (ilk tur açılıştan birkaç dakika sonra).</summary>
public sealed class DataRetentionWorker : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    public static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(3);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DataRetentionWorker> _logger;

    public DataRetentionWorker(IServiceScopeFactory scopeFactory, ILogger<DataRetentionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<DataRetentionService>()
                        .RunOnceAsync(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Saklama/imha işi hata verdi.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
