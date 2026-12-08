using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

/// <summary>
/// Audit High #3 fix: broadcast notifications (UserId == null) now track read state
/// PER USER via the NotificationReads join table instead of the single shared
/// Notification.IsRead row. User-specific notifications (UserId != null) keep their
/// original row-level IsRead/ReadAt behavior unchanged.
/// </summary>
public class NotificationRepository : INotificationRepository
{
    private readonly ApplicationDbContext _context;

    public NotificationRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Notification>> GetUserNotificationsAsync(
        int? userId,
        int take = 20,
        bool includeRead = false,
        CancellationToken cancellationToken = default)
    {
        var readRows = _context.NotificationReads
            .AsNoTracking()
            .Where(r => userId.HasValue && r.UserId == userId.Value);

        var query =
            from notification in _context.Notifications.AsNoTracking()
            join read in readRows
                on notification.Id equals read.NotificationId into notificationReads
            from read in notificationReads.DefaultIfEmpty()
            where notification.UserId == null || notification.UserId == userId
            select new { Notification = notification, Read = read };

        if (!includeRead)
            query = query.Where(row =>
                (row.Notification.UserId == null && row.Read == null)
                || (row.Notification.UserId != null && !row.Notification.IsRead));

        return await query
            .OrderByDescending(row => row.Notification.CreatedAt)
            .ThenByDescending(row => row.Notification.Id)
            .Take(take)
            .Select(row => new Notification
            {
                Id = row.Notification.Id,
                UserId = row.Notification.UserId,
                Type = row.Notification.Type,
                Title = row.Notification.Title,
                Message = row.Notification.Message,
                IsRead = row.Notification.UserId == null
                    ? row.Read != null
                    : row.Notification.IsRead,
                ReadAt = row.Notification.UserId == null
                    ? row.Read == null ? null : row.Read.ReadAt
                    : row.Notification.ReadAt,
                CreatedAt = row.Notification.CreatedAt,
                EntityType = row.Notification.EntityType,
                EntityId = row.Notification.EntityId,
                NavigationUrl = row.Notification.NavigationUrl
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetUnreadCountAsync(int? userId, CancellationToken cancellationToken = default)
    {
        // Per-user unread:
        //  - broadcasts (UserId == null) with NO NotificationReads row for this user, plus
        //  - user-specific rows (UserId == userId) that are not row-level read.
        return await _context.Notifications
            .CountAsync(n =>
                (n.UserId == null
                    && !_context.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == userId))
                || (n.UserId == userId && !n.IsRead),
                cancellationToken);
    }

    public async Task<Notification?> GetByIdAsync(int id)
    {
        return await _context.Notifications.FindAsync(id);
    }

    public async Task AddAsync(Notification notification)
    {
        await _context.Notifications.AddAsync(notification);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(Notification notification)
    {
        _context.Notifications.Update(notification);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> MarkAsReadAsync(int id, int? userId)
    {
        // Sahiplik kontrolü: bildirim broadcast (UserId == null) veya çağıran kullanıcıya ait olmalı.
        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && (n.UserId == null || n.UserId == userId));

        if (notification == null) return false;

        if (notification.UserId != null)
        {
            // User-specific: ORIGINAL behavior — flip the row-level flag.
            if (notification.IsRead) return true;
            notification.IsRead = true;
            notification.ReadAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        // Broadcast: record per-user read state; DO NOT touch the shared row's IsRead.
        if (!userId.HasValue) return true; // anonymous/guest: nothing to record

        var alreadyRead = await _context.NotificationReads
            .AnyAsync(r => r.NotificationId == id && r.UserId == userId.Value);
        if (alreadyRead) return true; // idempotent

        try
        {
            await _context.NotificationReads.AddAsync(new NotificationRead
            {
                NotificationId = id,
                UserId = userId.Value,
                ReadAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Concurrent duplicate hit the unique index — treat as success (idempotent).
            _context.ChangeTracker.Clear();
        }

        return true;
    }

    public async Task MarkAllAsReadAsync(int? userId)
    {
        var now = DateTime.UtcNow;

        if (userId.HasValue)
        {
            // Broadcast branch: insert NotificationReads rows for every broadcast this user
            // hasn't already read. (INSERT, not UPDATE — does not flip the shared row.)
            var alreadyReadIds = await _context.NotificationReads
                .Where(r => r.UserId == userId.Value)
                .Select(r => r.NotificationId)
                .ToListAsync();

            var unreadBroadcastIds = await _context.Notifications
                .Where(n => n.UserId == null && !alreadyReadIds.Contains(n.Id))
                .Select(n => n.Id)
                .ToListAsync();

            if (unreadBroadcastIds.Count > 0)
            {
                var newReads = unreadBroadcastIds.Select(nid => new NotificationRead
                {
                    NotificationId = nid,
                    UserId = userId.Value,
                    ReadAt = now
                });
                await _context.NotificationReads.AddRangeAsync(newReads);
                await _context.SaveChangesAsync();
            }
        }

        // User-specific branch: keep the row-level mark-as-read.
        // Guarded so ExecuteUpdateAsync (unsupported by EF InMemory) only runs when there
        // is actually a user-specific unread row to update.
        var hasUserSpecificUnread = userId.HasValue && await _context.Notifications
            .AnyAsync(n => n.UserId == userId.Value && !n.IsRead);

        if (hasUserSpecificUnread)
        {
            await _context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAt, (DateTime?)now));
        }
    }

    public async Task<bool> HasRecentUnreadOfTypeAsync(NotificationType type, string entityType, int entityId, TimeSpan window)
    {
        // INTENTIONALLY GLOBAL (row-level !IsRead). This is a broadcast-dedup window that
        // prevents emitting a duplicate broadcast of the same type/entity within the window.
        // It is NOT a per-user concern; making it per-user would re-introduce duplicate broadcasts.
        var since = DateTime.UtcNow - window;
        return await _context.Notifications
            .AnyAsync(n => n.Type == type
                        && n.EntityType == entityType
                        && n.EntityId == entityId
                        && !n.IsRead
                        && n.CreatedAt >= since);
    }
}
