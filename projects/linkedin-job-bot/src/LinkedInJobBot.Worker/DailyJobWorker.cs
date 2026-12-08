using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Services;
using Microsoft.Extensions.Options;

namespace LinkedInJobBot.Worker;

public sealed class DailyJobWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JobBotOptions _options;
    private readonly ILogger<DailyJobWorker> _logger;

    public DailyJobWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<JobBotOptions> options,
        ILogger<DailyJobWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("LinkedIn Job Bot Worker başlatıldı. Günlük çalışma: {Time} UTC", _options.RunTimeUtc);

        if (_options.RunOnStartup)
        {
            _logger.LogInformation("Başlangıç taraması başlıyor...");
            await RunOnceAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = GetDelayUntilNextRun(_options.RunTimeUtc);
            _logger.LogInformation("Sonraki tarama: {NextRun} UTC ({Minutes} dk sonra)", DateTime.UtcNow.Add(delay), (int)delay.TotalMinutes);

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }

            await RunOnceAsync(stoppingToken);
        }
    }

    internal static TimeSpan GetDelayUntilNextRun(string runTimeUtc)
    {
        if (!TimeSpan.TryParse(runTimeUtc, out var targetTime))
        {
            targetTime = new TimeSpan(6, 0, 0);
        }

        var now = DateTime.UtcNow;
        var next = now.Date.Add(targetTime);
        if (next <= now)
        {
            next = next.AddDays(1);
        }

        return next - now;
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var orchestrator = scope.ServiceProvider.GetRequiredService<IJobApplicationOrchestrator>();
            var summary = await orchestrator.RunDailyRunAsync(cancellationToken);
            _logger.LogInformation("Tamamlandı → Bulunan: {Found}, Başvuru: {Applied}, Atlanan: {Skipped}, Hata: {Failed}",
                summary.JobsFound, summary.Applied, summary.Skipped, summary.Failed);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Günlük tarama başarısız");
        }
    }
}
