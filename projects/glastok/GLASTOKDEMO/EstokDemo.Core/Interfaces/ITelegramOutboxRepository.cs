using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface ITelegramOutboxRepository
{
    Task EnqueueAsync(IEnumerable<(string ChatId, string Message)> messages, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TelegramOutbox>> DequeuePendingAsync(int take, CancellationToken cancellationToken = default);
    Task UpdateAsync(TelegramOutbox item, CancellationToken cancellationToken = default);
    Task<int> CountPendingAsync(CancellationToken cancellationToken = default);
}
