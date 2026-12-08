using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice.Gateways;

public class MockGateway : IEInvoiceGateway
{
    private readonly ILogger<MockGateway> _logger;
    private static readonly Random _rng = new();

    public MockGateway(ILogger<MockGateway> logger)
    {
        _logger = logger;
    }

    public async Task<SendResult> SendInvoiceAsync(EInvoiceEnvelope envelope, CancellationToken ct)
    {
        await Task.Delay(1000, ct);

        var success = _rng.NextDouble() < 0.9;
        var envelopeId = $"MOCK-ENV-{Guid.NewGuid():N}"[..24];

        _logger.LogInformation("MockGateway: SendInvoice UUID={Uuid} Success={Success}",
            envelope.InvoiceUuid, success);

        return success
            ? new SendResult(true, envelopeId, null, null)
            : new SendResult(false, null, "MOCK_ERR", "Simüle edilmiş gönderim hatası");
    }

    public async Task<StatusResult> GetStatusAsync(string envelopeId, CancellationToken ct)
    {
        await Task.Delay(500, ct);

        var roll = _rng.NextDouble();
        var status = roll < 0.7 ? "Accepted" : roll < 0.85 ? "Pending" : "Rejected";

        return new StatusResult(true, status,
            status == "Accepted" ? "1200" : status == "Rejected" ? "1300" : null,
            status == "Accepted" ? "Başarılı" : status == "Rejected" ? "Geçersiz belge" : null,
            DateTime.UtcNow);
    }

    public async Task<CancelResult> CancelInvoiceAsync(string invoiceUuid, string reason, CancellationToken ct)
    {
        await Task.Delay(500, ct);
        return new CancelResult(true, null, null);
    }

    public async Task<PayerCheckResult> IsEInvoicePayerAsync(string taxNumber, CancellationToken ct)
    {
        await Task.Delay(300, ct);

        if (string.IsNullOrWhiteSpace(taxNumber))
            return new PayerCheckResult(false, null, null, DateTime.UtcNow);

        var lastDigit = taxNumber[^1] - '0';
        var isRegistered = lastDigit % 2 == 0;

        return new PayerCheckResult(
            isRegistered,
            isRegistered ? $"urn:mail:default@mock-{taxNumber}.com" : null,
            isRegistered ? $"Mock Firma ({taxNumber})" : null,
            DateTime.UtcNow);
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(CancellationToken ct)
    {
        await Task.Delay(200, ct);
        return new ConnectionTestResult(true, "Mock gateway bağlantısı başarılı", "Mock v1.0");
    }
}
