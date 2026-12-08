using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.EInvoice.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice.Workers;

public class EInvoiceOutboxWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EInvoiceOutboxWorker> _logger;
    private static readonly TimeSpan _pollingInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _baseRetryDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromHours(4);

    public EInvoiceOutboxWorker(IServiceScopeFactory scopeFactory, ILogger<EInvoiceOutboxWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("EInvoiceOutboxWorker başlatıldı.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "EInvoiceOutboxWorker döngüsünde hata.");
            }

            await Task.Delay(_pollingInterval, stoppingToken);
        }
    }

    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var outboxRepo = scope.ServiceProvider.GetRequiredService<IEInvoiceOutboxRepository>();
        var companyRepo = scope.ServiceProvider.GetRequiredService<ICompanyProfileRepository>();
        var invoiceRepo = scope.ServiceProvider.GetRequiredService<IInvoiceRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var gatewayFactory = scope.ServiceProvider.GetRequiredService<IEInvoiceGatewayFactory>();
        var xmlStorage = scope.ServiceProvider.GetRequiredService<IEInvoiceXmlStorage>();

        var company = await companyRepo.GetActiveAsync();
        if (company == null) return;

        var credentials = new GatewayCredentials(
            company.EncryptedUsername, company.EncryptedPassword,
            company.EncryptedApiKey, company.GatewayBaseUrl,
            company.TaxNumber, company.SenderAlias, company.IsProduction);

        var gateway = gatewayFactory.Create(company.EInvoiceIntegrator, credentials);
        var pending = await outboxRepo.GetPendingAsync(10);

        foreach (var outbox in pending)
        {
            try
            {
                outbox.Status = EInvoiceDocumentStatus.Sending;
                await outboxRepo.UpdateAsync(outbox);
                await unitOfWork.SaveChangesAsync(ct);

                var invoice = outbox.Invoice ?? await invoiceRepo.GetByIdWithItemsAsync(outbox.InvoiceId);
                if (invoice == null)
                {
                    outbox.Status = EInvoiceDocumentStatus.Failed;
                    outbox.LastError = "Fatura bulunamadı.";
                    await outboxRepo.UpdateAsync(outbox);
                    await unitOfWork.SaveChangesAsync(ct);
                    continue;
                }

                var xmlContent = outbox.UblXmlPath != null
                    ? await xmlStorage.ReadXmlAsync(outbox.UblXmlPath)
                    : null;

                if (string.IsNullOrEmpty(xmlContent))
                {
                    outbox.Status = EInvoiceDocumentStatus.Failed;
                    outbox.LastError = "XML içeriği bulunamadı.";
                    await outboxRepo.UpdateAsync(outbox);
                    await unitOfWork.SaveChangesAsync(ct);
                    continue;
                }

                var envelope = new EInvoiceEnvelope(
                    outbox.InvoiceUuid,
                    outbox.InvoiceNumber,
                    outbox.Scenario.ToString(),
                    outbox.DocumentType,
                    xmlContent,
                    company.TaxNumber,
                    company.SenderAlias,
                    invoice.Customer?.TaxNumber ?? "",
                    invoice.Customer?.EInvoiceAlias,
                    outbox.InvoiceUuid.ToString()
                );

                var result = await gateway.SendInvoiceAsync(envelope, ct);

                if (result.Success)
                {
                    outbox.Status = EInvoiceDocumentStatus.Sent;
                    outbox.EnvelopeId = result.EnvelopeId;
                    outbox.SentAt = DateTime.UtcNow;

                    invoice.EInvoiceDocumentStatus = EInvoiceDocumentStatus.Sent;
                    invoice.EInvoiceSentAt = DateTime.UtcNow;
                    await invoiceRepo.UpdateAsync(invoice);

                    _logger.LogInformation("e-Fatura gönderildi: UUID={Uuid}, EnvelopeId={EnvelopeId}",
                        outbox.InvoiceUuid, result.EnvelopeId);
                }
                else
                {
                    outbox.RetryCount++;
                    outbox.LastError = result.ErrorMessage;

                    if (outbox.RetryCount >= outbox.MaxRetries)
                    {
                        outbox.Status = EInvoiceDocumentStatus.Failed;
                        invoice.EInvoiceDocumentStatus = EInvoiceDocumentStatus.Failed;
                        await invoiceRepo.UpdateAsync(invoice);
                        _logger.LogWarning("e-Fatura max retry aşıldı: UUID={Uuid}", outbox.InvoiceUuid);
                    }
                    else
                    {
                        outbox.Status = EInvoiceDocumentStatus.Pending;
                        var delay = TimeSpan.FromTicks(
                            Math.Min(_baseRetryDelay.Ticks * (long)Math.Pow(2, outbox.RetryCount), _maxRetryDelay.Ticks));
                        outbox.NextRetryAt = DateTime.UtcNow.Add(delay);
                    }
                }

                await outboxRepo.UpdateAsync(outbox);
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Outbox işleme hatası: OutboxId={OutboxId}", outbox.Id);

                outbox.RetryCount++;
                outbox.LastError = ex.Message;
                outbox.Status = outbox.RetryCount >= outbox.MaxRetries
                    ? EInvoiceDocumentStatus.Failed
                    : EInvoiceDocumentStatus.Pending;
                outbox.NextRetryAt = DateTime.UtcNow.Add(_baseRetryDelay);

                await outboxRepo.UpdateAsync(outbox);
                await unitOfWork.SaveChangesAsync(ct);
            }
        }
    }
}
