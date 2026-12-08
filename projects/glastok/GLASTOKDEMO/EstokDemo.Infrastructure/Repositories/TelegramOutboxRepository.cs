using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public sealed class TelegramOutboxRepository : ITelegramOutboxRepository
{
    private readonly ApplicationDbContext _context;

    public TelegramOutboxRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task EnqueueAsync(
        IEnumerable<(string ChatId, string Message)> messages,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var rows = messages
            .Where(m => !string.IsNullOrWhiteSpace(m.ChatId) && !string.IsNullOrWhiteSpace(m.Message))
            .Select(m => new TelegramOutbox
            {
                ChatId = m.ChatId.Trim(),
                Message = m.Message.Length > 4000 ? m.Message[..4000] : m.Message,
                Status = TelegramOutboxStatus.Pending,
                CreatedAt = now,
                NextRetryAt = now
            })
            .ToList();

        if (rows.Count == 0)
            return;

        await _context.TelegramOutbox.AddRangeAsync(rows, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TelegramOutbox>> DequeuePendingAsync(
        int take,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var pending = await _context.TelegramOutbox
            .AsTracking()
            .Where(x => x.Status == TelegramOutboxStatus.Pending
                        && (x.NextRetryAt == null || x.NextRetryAt <= now))
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        foreach (var item in pending)
            item.Status = TelegramOutboxStatus.Sending;

        if (pending.Count > 0)
            await _context.SaveChangesAsync(cancellationToken);

        return pending;
    }

    public Task UpdateAsync(TelegramOutbox item, CancellationToken cancellationToken = default)
    {
        _context.TelegramOutbox.Update(item);
        return _context.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken = default)
        => _context.TelegramOutbox
            .AsNoTracking()
            .CountAsync(x => x.Status == TelegramOutboxStatus.Pending, cancellationToken);
}
