namespace EstokDemo.Core.Entities;

public class EInvoiceAuditLog
{
    public long Id { get; set; }
    public int InvoiceId { get; set; }
    public long? OutboxId { get; set; }

    public string Action { get; set; } = string.Empty;
    public string? OldStatus { get; set; }
    public string? NewStatus { get; set; }

    public string? GatewayRequest { get; set; }
    public string? GatewayResponse { get; set; }
    public string? ErrorMessage { get; set; }

    public string? UserId { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public Invoice? Invoice { get; set; }
    public EInvoiceOutbox? Outbox { get; set; }
}
