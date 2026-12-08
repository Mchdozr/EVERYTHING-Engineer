namespace EstokDemo.Application.DTOs;

public class SendEInvoiceResponse
{
    public long OutboxId { get; set; }
    public Guid InvoiceUuid { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Message { get; set; }
    public List<string> Errors { get; set; } = new();
    public bool Success => Errors.Count == 0;
}

public class EInvoiceStatusDto
{
    public int InvoiceId { get; set; }
    public Guid InvoiceUuid { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Scenario { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? EnvelopeId { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public string? GibResponseCode { get; set; }
    public string? GibResponseMessage { get; set; }
}

public class CancelEInvoiceResponse
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}

public class CustomerEInvoiceCheckDto
{
    public int CustomerId { get; set; }
    public string? TaxNumber { get; set; }
    public bool IsEInvoicePayer { get; set; }
    public string? Alias { get; set; }
    public DateTime CheckedAt { get; set; }
}

public class EInvoiceDashboardDto
{
    public int Pending { get; set; }
    public int Sent { get; set; }
    public int Accepted { get; set; }
    public int Rejected { get; set; }
    public int Failed { get; set; }
    public int Cancelled { get; set; }
    public int TotalThisMonth { get; set; }
}

public class EInvoiceOutboxDto
{
    public long Id { get; set; }
    public int InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public Guid InvoiceUuid { get; set; }
    public string Scenario { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? EnvelopeId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public string? GibResponseMessage { get; set; }
    public string? LastError { get; set; }
    public int RetryCount { get; set; }
}

public class EInvoiceAuditLogDto
{
    public string Action { get; set; } = string.Empty;
    public string? OldStatus { get; set; }
    public string? NewStatus { get; set; }
    public string? ErrorMessage { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedAt { get; set; }
}
