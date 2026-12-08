using System.Globalization;
using EstokDemo.Core;
using EstokDemo.Core.Enums;

namespace EstokDemo.Application.DTOs;

public class NotificationDto
{
    public int Id { get; set; }
    public NotificationType Type { get; set; }
    public string TypeName => Type.ToString();
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    /// <summary>
    /// Read state relative to the REQUESTING user. For broadcast notifications this is true only
    /// if this user has read it (NotificationReads); for user-specific notifications it is the
    /// row-level flag. (Audit High #3.)
    /// </summary>
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string? NavigationUrl { get; set; }
    public string TimeAgo => CalculateTimeAgo();

    private string CalculateTimeAgo()
    {
        var createdUtc = TurkeyTime.AssumeUtc(CreatedAt);
        var span = DateTime.UtcNow - createdUtc;
        if (span.TotalMinutes < 1) return "Simdi";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} dk once";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} saat once";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} gun once";
        return TurkeyTime.UtcToTurkey(createdUtc).ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("tr-TR"));
    }
}

public class NotificationCountDto
{
    public int UnreadCount { get; set; }
    public int TotalCount { get; set; }
}
