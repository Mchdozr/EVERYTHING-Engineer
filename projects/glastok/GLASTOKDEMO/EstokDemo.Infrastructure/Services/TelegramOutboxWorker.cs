using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Services;

public sealed class TelegramOutboxWorker : BackgroundService
{
    public const int BatchSize = 20;
    public const int MaxParallelSends = 4;
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramOutboxWorker> _logger;

    public TelegramOutboxWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramOutboxWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var startupScope = _scopeFactory.CreateScope();
        var telegram = startupScope.ServiceProvider.GetRequiredService<ITelegramService>();
        await telegram.EnsureReadyAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Telegram outbox döngüsü hata verdi.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    internal async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<ITelegramOutboxRepository>();
        var telegram = scope.ServiceProvider.GetRequiredService<ITelegramService>();
        var pending = await outbox.DequeuePendingAsync(BatchSize, cancellationToken);
        if (pending.Count == 0)
            return;

        var outcomes = new (TelegramOutbox Item, bool Sent)[pending.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, pending.Count),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxParallelSends,
                CancellationToken = cancellationToken
            },
            async (index, ct) =>
            {
                var item = pending[index];
                var sent = await telegram.SendMessageAsync(item.ChatId, item.Message, ct);
                outcomes[index] = (item, sent);
            });

        foreach (var (item, sent) in outcomes)
        {
            item.AttemptCount++;
            if (sent)
            {
                item.Status = TelegramOutboxStatus.Sent;
                item.SentAt = DateTime.UtcNow;
                item.LastError = null;
            }
            else if (item.AttemptCount >= 8)
            {
                item.Status = TelegramOutboxStatus.Failed;
                item.LastError = "Max retry aşıldı.";
            }
            else
            {
                item.Status = TelegramOutboxStatus.Pending;
                item.NextRetryAt = DateTime.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, item.AttemptCount) * 5));
                item.LastError = "Telegram gönderimi başarısız.";
            }

            await outbox.UpdateAsync(item, cancellationToken);
        }

        GlastokMetrics.SetTelegramOutboxBacklog(await outbox.CountPendingAsync(cancellationToken));
    }
}
