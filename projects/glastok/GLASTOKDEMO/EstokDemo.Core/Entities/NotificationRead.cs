namespace EstokDemo.Core.Entities;

/// <summary>
/// Per-user read state for a notification.
/// Records that user <see cref="UserId"/> has read notification <see cref="NotificationId"/> at <see cref="ReadAt"/>.
///
/// This join table fixes Audit High #3: broadcast notifications (Notification.UserId == null)
/// previously shared a single row-level IsRead flag, so the first user to read one cleared it
/// for everyone. Read state for broadcasts is now tracked per (NotificationId, UserId) here.
///
/// User-specific notifications (Notification.UserId != null) continue to use the row-level
/// Notification.IsRead / ReadAt flags and do NOT create rows here.
/// </summary>
public class NotificationRead
{
    public int Id { get; set; }

    public int NotificationId { get; set; }

    public int UserId { get; set; }

    public DateTime ReadAt { get; set; } = DateTime.UtcNow;

    // Navigation property
    public Notification? Notification { get; set; }
}
