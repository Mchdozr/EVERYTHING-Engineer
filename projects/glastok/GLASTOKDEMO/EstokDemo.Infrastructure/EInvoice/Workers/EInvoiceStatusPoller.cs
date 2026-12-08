using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice.Workers;

public class EInvoiceStatusPoller : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EInvoiceStatusPoller> _logger;
    private static readonly TimeSpan _pollingInterval = TimeSpan.FromSeconds(60);

    public EInvoiceStatusPoller(IServiceScopeFactory scopeFactory, ILogger<EInvoiceStatusPoller> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("EInvoiceStatusPoller başlatıldı.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PollStatusesAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "EInvoiceStatusPoller döngüsünde hata.");
            }

            await Task.Delay(_pollingInterval, stoppingToken);
        }
    }

    private async Task PollStatusesAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var outboxRepo = scope.ServiceProvider.GetRequiredService<IEInvoiceOutboxRepository>();
        var companyRepo = scope.ServiceProvider.GetRequiredService<ICompanyProfileRepository>();
        var invoiceRepo = scope.ServiceProvider.GetRequiredService<IInvoiceRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var gatewayFactory = scope.ServiceProvider.GetRequiredService<IEInvoiceGatewayFactory>();

        var company = await companyRepo.GetActiveAsync();
        if (company == null) return;

        var credentials = new GatewayCredentials(
            company.EncryptedUsername, company.EncryptedPassword,
            company.EncryptedApiKey, company.GatewayBaseUrl,
            company.TaxNumber, company.SenderAlias, company.IsProduction);

        var gateway = gatewayFactory.Create(company.EInvoiceIntegrator, credentials);
        var sentItems = await outboxRepo.GetByStatusAsync(EInvoiceDocumentStatus.Sent, 20);

        foreach (var outbox in sentItems)
        {
            if (string.IsNullOrEmpty(outbox.EnvelopeId)) continue;

            try
            {
                var result = await gateway.GetStatusAsync(outbox.EnvelopeId, ct);
                if (!result.Success) continue;

                var newStatus = result.Status switch
                {
                    "Accepted" => EInvoiceDocumentStatus.Accepted,
                    "Rejected" => EInvoiceDocumentStatus.Rejected,
                    _ => (EInvoiceDocumentStatus?)null
                };

                if (newStatus == null) continue;

                outbox.Status = newStatus.Value;
                outbox.GibResponseCode = result.GibResponseCode;
                outbox.GibResponseMessage = result.GibResponseMessage;

                if (newStatus == EInvoiceDocumentStatus.Accepted)
                    outbox.AcceptedAt = DateTime.UtcNow;
                else if (newStatus == EInvoiceDocumentStatus.Rejected)
                    outbox.RejectedAt = DateTime.UtcNow;

                await outboxRepo.UpdateAsync(outbox);

                var invoice = await invoiceRepo.GetByIdAsync(outbox.InvoiceId);
                if (invoice != null)
                {
                    invoice.EInvoiceDocumentStatus = newStatus.Value;
                    if (newStatus == EInvoiceDocumentStatus.Accepted)
                        invoice.EInvoiceAcceptedAt = DateTime.UtcNow;
                    await invoiceRepo.UpdateAsync(invoice);
                }

                await unitOfWork.SaveChangesAsync(ct);

                _logger.LogInformation("e-Fatura durumu güncellendi: UUID={Uuid}, Status={Status}",
                    outbox.InvoiceUuid, newStatus);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Status polling hatası: OutboxId={OutboxId}", outbox.Id);
            }
        }
    }
}
