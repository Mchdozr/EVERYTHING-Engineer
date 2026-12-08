namespace EstokDemo.Core.Interfaces;

public interface IEInvoiceGateway
{
    Task<SendResult> SendInvoiceAsync(EInvoiceEnvelope envelope, CancellationToken ct);
    Task<StatusResult> GetStatusAsync(string envelopeId, CancellationToken ct);
    Task<CancelResult> CancelInvoiceAsync(string invoiceUuid, string reason, CancellationToken ct);
    Task<PayerCheckResult> IsEInvoicePayerAsync(string taxNumber, CancellationToken ct);
    Task<ConnectionTestResult> TestConnectionAsync(CancellationToken ct);
}

public record EInvoiceEnvelope(
    Guid InvoiceUuid,
    string InvoiceNumber,
    string Scenario,
    string DocumentType,
    string UblXml,
    string SenderTaxNumber,
    string? SenderAlias,
    string ReceiverTaxNumber,
    string? ReceiverAlias,
    string IdempotencyKey
);

public record SendResult(bool Success, string? EnvelopeId, string? ErrorCode, string? ErrorMessage);
public record StatusResult(bool Success, string Status, string? GibResponseCode, string? GibResponseMessage, DateTime? StatusDate);
public record CancelResult(bool Success, string? ErrorCode, string? ErrorMessage);
public record PayerCheckResult(bool IsRegistered, string? Alias, string? Title, DateTime CheckedAt);
public record ConnectionTestResult(bool Success, string Message, string? IntegratorVersion);
