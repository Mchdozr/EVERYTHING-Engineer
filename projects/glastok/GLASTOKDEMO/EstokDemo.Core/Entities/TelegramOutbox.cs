namespace EstokDemo.Core.Entities;

public enum TelegramOutboxStatus
{
    Pending = 0,
    Sending = 1,
    Sent = 2,
    Failed = 3
}

public sealed class TelegramOutbox
{
    public long Id { get; set; }
    public string ChatId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public TelegramOutboxStatus Status { get; set; } = TelegramOutboxStatus.Pending;
    public int AttemptCount { get; set; }
    public DateTime? NextRetryAt { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
}
