using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;

namespace EstokDemo.Core.Interfaces;

public interface INotificationRepository
{
    /// <summary>
    /// Returns notifications visible to the user: broadcasts (UserId == null) plus the user's own.
    /// The returned entities' IsRead/ReadAt are computed PER REQUESTING USER — for broadcasts they
    /// reflect whether THIS user has a NotificationReads row; for user-specific they use the row flags.
    /// </summary>
    Task<IEnumerable<Notification>> GetUserNotificationsAsync(
        int? userId,
        int take = 20,
        bool includeRead = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Unread count for the requesting user. Broadcasts count as unread until the user has a
    /// NotificationReads row; user-specific rows count via their row-level IsRead flag.
    /// </summary>
    Task<int> GetUnreadCountAsync(int? userId, CancellationToken cancellationToken = default);
    Task<Notification?> GetByIdAsync(int id);
    Task AddAsync(Notification notification);
    Task UpdateAsync(Notification notification);
    /// <summary>
    /// Mark notification as read with ownership check.
    /// Returns true if marked, false if not found or not owned by user.
    /// Broadcast notifications (UserId == null) are accessible by any authenticated user and
    /// record read state PER USER in NotificationReads (the shared row's IsRead is NOT touched).
    /// User-specific notifications keep the original row-level IsRead behavior. Idempotent.
    /// </summary>
    Task<bool> MarkAsReadAsync(int id, int? userId);

    /// <summary>
    /// Marks all of the user's visible notifications as read FOR THIS USER only:
    /// inserts NotificationReads rows for unread broadcasts and flips row-level IsRead for the
    /// user's own notifications. Does not affect other users' read state.
    /// </summary>
    Task MarkAllAsReadAsync(int? userId);

    /// <summary>
    /// Belirli tipte ve entity hedefinde son <paramref name="window"/> sure icinde okunmamis
    /// notification var mi — duplicate uyari onleme amaciyla.
    /// </summary>
    Task<bool> HasRecentUnreadOfTypeAsync(NotificationType type, string entityType, int entityId, TimeSpan window);
}
