using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Application.Services;

public class EInvoiceOrchestrator : IEInvoiceOrchestrator
{
    private readonly IInvoiceRepository _invoiceRepo;
    private readonly ICustomerRepository _customerRepo;
    private readonly ICompanyProfileRepository _companyRepo;
    private readonly IEInvoiceOutboxRepository _outboxRepo;
    private readonly IEInvoiceGatewayFactory _gatewayFactory;
    private readonly IUblTrXmlBuilder _xmlBuilder;
    private readonly IEInvoiceXmlStorage _xmlStorage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<EInvoiceOrchestrator> _logger;

    public EInvoiceOrchestrator(
        IInvoiceRepository invoiceRepo,
        ICustomerRepository customerRepo,
        ICompanyProfileRepository companyRepo,
        IEInvoiceOutboxRepository outboxRepo,
        IEInvoiceGatewayFactory gatewayFactory,
        IUblTrXmlBuilder xmlBuilder,
        IEInvoiceXmlStorage xmlStorage,
        IUnitOfWork unitOfWork,
        ILogger<EInvoiceOrchestrator> logger)
    {
        _invoiceRepo = invoiceRepo;
        _customerRepo = customerRepo;
        _companyRepo = companyRepo;
        _outboxRepo = outboxRepo;
        _gatewayFactory = gatewayFactory;
        _xmlBuilder = xmlBuilder;
        _xmlStorage = xmlStorage;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<SendEInvoiceResponse> SendEInvoiceAsync(int invoiceId, string? userId = null)
    {
        var response = new SendEInvoiceResponse();

        var invoice = await _invoiceRepo.GetByIdWithItemsAsync(invoiceId);
        if (invoice == null)
        {
            response.Errors.Add("Fatura bulunamadı.");
            return response;
        }

        if (invoice.Status != InvoiceStatus.Issued)
        {
            response.Errors.Add("Sadece kesilmiş faturalar e-fatura olarak gönderilebilir.");
            return response;
        }

        if (invoice.EInvoiceDocumentStatus == EInvoiceDocumentStatus.Accepted)
        {
            response.Errors.Add("Bu fatura zaten kabul edilmiş bir e-fatura.");
            return response;
        }

        // Batch 6 fix#5 — bilinçli olarak iptal edilmiş (Cancelled) bir e-fatura yeniden
        // GİB'e gönderilemez (vergi/uyum: iptal edilen belge tekrar resmî gönderilmemeli).
        // İstemci IsRetryable atlansa bile sunucu nihai kapı olarak reddeder.
        if (invoice.EInvoiceDocumentStatus == EInvoiceDocumentStatus.Cancelled)
        {
            response.Errors.Add("Bilinçli olarak iptal edilmiş bir e-fatura yeniden gönderilemez.");
            return response;
        }

        if (invoice.EInvoiceDocumentStatus == EInvoiceDocumentStatus.Pending ||
            invoice.EInvoiceDocumentStatus == EInvoiceDocumentStatus.Sending ||
            invoice.EInvoiceDocumentStatus == EInvoiceDocumentStatus.Sent)
        {
            response.Errors.Add("Bu fatura zaten gönderim sürecinde.");
            return response;
        }

        var company = await _companyRepo.GetActiveAsync();
        if (company == null)
        {
            response.Errors.Add("Şirket profili yapılandırılmamış.");
            return response;
        }

        var customer = invoice.Customer ?? await _customerRepo.GetByIdAsync(invoice.CustomerId);
        if (customer == null)
        {
            response.Errors.Add("Müşteri bilgisi bulunamadı.");
            return response;
        }

        if (string.IsNullOrWhiteSpace(customer.TaxNumber))
        {
            response.Errors.Add("Müşteri VKN/TCKN bilgisi eksik.");
            return response;
        }

        var scenario = customer.IsEInvoicePayer == true
            ? EInvoiceScenario.TicariFatura
            : EInvoiceScenario.EArsiv;

        var uuid = Guid.NewGuid();
        invoice.EInvoiceUuid = uuid;
        invoice.EInvoiceScenario = scenario;

        var xmlResult = _xmlBuilder.Build(invoice, company, customer, scenario);
        if (!xmlResult.Success)
        {
            response.Errors.AddRange(xmlResult.Errors);
            return response;
        }

        var year = DateTime.UtcNow.Year;
        var seq = await _outboxRepo.GetNextSequenceNumberAsync(year);
        var eInvoiceNumber = $"{company.InvoiceSeriesPrefix}{year}{seq:D9}";

        var xmlPath = await _xmlStorage.SaveOutgoingXmlAsync(uuid, xmlResult.Xml!);

        var outbox = new EInvoiceOutbox
        {
            InvoiceId = invoiceId,
            InvoiceUuid = uuid,
            InvoiceNumber = eInvoiceNumber,
            Scenario = scenario,
            DocumentType = invoice.Type == InvoiceType.Return ? "IADE" : "SATIS",
            UblXmlPath = xmlPath,
            Status = EInvoiceDocumentStatus.Pending,
            CreatedByUserId = userId
        };

        await _outboxRepo.AddAsync(outbox);
        invoice.EInvoiceDocumentStatus = EInvoiceDocumentStatus.Pending;
        await _invoiceRepo.UpdateAsync(invoice);
        await _unitOfWork.SaveChangesAsync();

        _logger.LogInformation("e-Fatura kuyruğa alındı: InvoiceId={InvoiceId}, UUID={Uuid}, Scenario={Scenario}",
            invoiceId, uuid, scenario);

        response.OutboxId = outbox.Id;
        response.InvoiceUuid = uuid;
        response.InvoiceNumber = eInvoiceNumber;
        response.Status = "Pending";
        response.Message = "e-Fatura kuyruğa alındı.";
        return response;
    }

    public async Task<EInvoiceStatusDto?> GetEInvoiceStatusAsync(int invoiceId)
    {
        var outbox = await _outboxRepo.GetByInvoiceIdAsync(invoiceId);
        if (outbox == null) return null;

        return new EInvoiceStatusDto
        {
            InvoiceId = outbox.InvoiceId,
            InvoiceUuid = outbox.InvoiceUuid,
            InvoiceNumber = outbox.InvoiceNumber,
            Scenario = outbox.Scenario.ToString(),
            Status = outbox.Status.ToString(),
            EnvelopeId = outbox.EnvelopeId,
            SentAt = outbox.SentAt,
            AcceptedAt = outbox.AcceptedAt,
            GibResponseCode = outbox.GibResponseCode,
            GibResponseMessage = outbox.GibResponseMessage
        };
    }

    public async Task<CancelEInvoiceResponse> CancelEInvoiceAsync(int invoiceId, string reason, string? userId = null)
    {
        var outbox = await _outboxRepo.GetByInvoiceIdAsync(invoiceId);
        if (outbox == null)
            return new CancelEInvoiceResponse { Success = false, ErrorMessage = "e-Fatura kaydı bulunamadı." };

        if (outbox.Status != EInvoiceDocumentStatus.Accepted)
            return new CancelEInvoiceResponse { Success = false, ErrorMessage = "Sadece kabul edilmiş e-faturalar iptal edilebilir." };

        var company = await _companyRepo.GetActiveAsync();
        if (company == null)
            return new CancelEInvoiceResponse { Success = false, ErrorMessage = "Şirket profili bulunamadı." };

        var credentials = new GatewayCredentials(
            company.EncryptedUsername, company.EncryptedPassword,
            company.EncryptedApiKey, company.GatewayBaseUrl,
            company.TaxNumber, company.SenderAlias, company.IsProduction);
        var gateway = _gatewayFactory.Create(company.EInvoiceIntegrator, credentials);

        var result = await gateway.CancelInvoiceAsync(outbox.InvoiceUuid.ToString(), reason, CancellationToken.None);

        if (result.Success)
        {
            outbox.Status = EInvoiceDocumentStatus.Cancelled;
            outbox.CancelledAt = DateTime.UtcNow;
            await _outboxRepo.UpdateAsync(outbox);

            var invoice = await _invoiceRepo.GetByIdAsync(invoiceId);
            if (invoice != null)
            {
                invoice.EInvoiceDocumentStatus = EInvoiceDocumentStatus.Cancelled;
                await _invoiceRepo.UpdateAsync(invoice);
            }

            await _unitOfWork.SaveChangesAsync();
        }

        return new CancelEInvoiceResponse
        {
            Success = result.Success,
            ErrorMessage = result.ErrorMessage
        };
    }

    public async Task<CustomerEInvoiceCheckDto> CheckCustomerEInvoiceStatusAsync(int customerId)
    {
        var customer = await _customerRepo.GetByIdAsync(customerId);
        if (customer == null)
            throw new Core.Exceptions.NotFoundException($"Müşteri bulunamadı: {customerId}");

        if (string.IsNullOrWhiteSpace(customer.TaxNumber))
            return new CustomerEInvoiceCheckDto
            {
                CustomerId = customerId,
                TaxNumber = customer.TaxNumber,
                IsEInvoicePayer = false,
                CheckedAt = DateTime.UtcNow
            };

        var company = await _companyRepo.GetActiveAsync();
        if (company == null)
            throw new InvalidOperationException("Şirket profili yapılandırılmamış.");

        var credentials = new GatewayCredentials(
            company.EncryptedUsername, company.EncryptedPassword,
            company.EncryptedApiKey, company.GatewayBaseUrl,
            company.TaxNumber, company.SenderAlias, company.IsProduction);
        var gateway = _gatewayFactory.Create(company.EInvoiceIntegrator, credentials);

        var result = await gateway.IsEInvoicePayerAsync(customer.TaxNumber, CancellationToken.None);

        customer.IsEInvoicePayer = result.IsRegistered;
        customer.EInvoiceAlias = result.Alias;
        customer.EInvoicePayerCheckedAt = DateTime.UtcNow;
        customer.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();

        return new CustomerEInvoiceCheckDto
        {
            CustomerId = customerId,
            TaxNumber = customer.TaxNumber,
            IsEInvoicePayer = result.IsRegistered,
            Alias = result.Alias,
            CheckedAt = DateTime.UtcNow
        };
    }

    public async Task<EInvoiceDashboardDto> GetDashboardAsync()
    {
        var stats = await _outboxRepo.GetDashboardStatsAsync();
        return new EInvoiceDashboardDto
        {
            Pending = stats.Pending,
            Sent = stats.Sent,
            Accepted = stats.Accepted,
            Rejected = stats.Rejected,
            Failed = stats.Failed,
            Cancelled = stats.Cancelled,
            TotalThisMonth = stats.TotalThisMonth
        };
    }

    public async Task<PagedResultDto<EInvoiceOutboxDto>> GetHistoryAsync(int pageNumber, int pageSize, int? status = null)
    {
        EInvoiceDocumentStatus? statusEnum = status.HasValue ? (EInvoiceDocumentStatus)status.Value : null;
        var (items, totalCount) = await _outboxRepo.GetPagedAsync(pageNumber, pageSize, statusEnum);

        return new PagedResultDto<EInvoiceOutboxDto>
        {
            Items = items.Select(e => new EInvoiceOutboxDto
            {
                Id = e.Id,
                InvoiceId = e.InvoiceId,
                InvoiceNumber = e.InvoiceNumber,
                InvoiceUuid = e.InvoiceUuid,
                Scenario = e.Scenario.ToString(),
                Status = e.Status.ToString(),
                CustomerName = e.Invoice?.Customer?.DisplayName,
                EnvelopeId = e.EnvelopeId,
                CreatedAt = e.CreatedAt,
                SentAt = e.SentAt,
                AcceptedAt = e.AcceptedAt,
                GibResponseMessage = e.GibResponseMessage,
                LastError = e.LastError,
                RetryCount = e.RetryCount
            }).ToList(),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<IEnumerable<EInvoiceAuditLogDto>> GetAuditLogsAsync(int invoiceId)
    {
        // Audit log'lar henüz repository'de yok, direkt context üzerinden sorgulamak yerine
        // basit bir implementasyon. Worker'lar audit log ekleyecek.
        return Enumerable.Empty<EInvoiceAuditLogDto>();
    }
}
