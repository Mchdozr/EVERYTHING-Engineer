using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface IEInvoiceOrchestrator
{
    Task<SendEInvoiceResponse> SendEInvoiceAsync(int invoiceId, string? userId = null);
    Task<EInvoiceStatusDto?> GetEInvoiceStatusAsync(int invoiceId);
    Task<CancelEInvoiceResponse> CancelEInvoiceAsync(int invoiceId, string reason, string? userId = null);
    Task<CustomerEInvoiceCheckDto> CheckCustomerEInvoiceStatusAsync(int customerId);
    Task<EInvoiceDashboardDto> GetDashboardAsync();
    Task<PagedResultDto<EInvoiceOutboxDto>> GetHistoryAsync(int pageNumber, int pageSize, int? status = null);
    Task<IEnumerable<EInvoiceAuditLogDto>> GetAuditLogsAsync(int invoiceId);
}
