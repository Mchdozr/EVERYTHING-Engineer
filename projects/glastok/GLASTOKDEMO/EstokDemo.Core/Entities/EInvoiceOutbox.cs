using EstokDemo.Core.Enums;

namespace EstokDemo.Core.Entities;

public class EInvoiceOutbox
{
    public long Id { get; set; }
    public int InvoiceId { get; set; }

    public Guid InvoiceUuid { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public EInvoiceScenario Scenario { get; set; }
    public string DocumentType { get; set; } = "SATIS";

    public string? UblXmlPath { get; set; }
    public string? SignedXmlPath { get; set; }
    public string? PdfPath { get; set; }

    public EInvoiceDocumentStatus Status { get; set; } = EInvoiceDocumentStatus.Pending;
    public string? EnvelopeId { get; set; }
    public string? GibResponseCode { get; set; }
    public string? GibResponseMessage { get; set; }

    public int RetryCount { get; set; }
    public int MaxRetries { get; set; } = 5;
    public DateTime? NextRetryAt { get; set; }
    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    public string? CreatedByUserId { get; set; }

    // Navigation
    public Invoice? Invoice { get; set; }
}
