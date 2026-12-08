using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;

namespace EstokDemo.Core.Interfaces;

public interface IEInvoiceOutboxRepository
{
    Task<EInvoiceOutbox?> GetByIdAsync(long id);
    Task<EInvoiceOutbox?> GetByInvoiceIdAsync(int invoiceId);
    Task<EInvoiceOutbox?> GetByUuidAsync(Guid uuid);
    Task<IEnumerable<EInvoiceOutbox>> GetPendingAsync(int batchSize);
    Task<IEnumerable<EInvoiceOutbox>> GetByStatusAsync(EInvoiceDocumentStatus status, int batchSize);
    Task<EInvoiceOutbox> AddAsync(EInvoiceOutbox outbox);
    Task UpdateAsync(EInvoiceOutbox outbox);
    Task<int> GetNextSequenceNumberAsync(int year);
    Task<EInvoiceDashboardStats> GetDashboardStatsAsync();
    Task<(IEnumerable<EInvoiceOutbox> Items, int TotalCount)> GetPagedAsync(
        int pageNumber, int pageSize, EInvoiceDocumentStatus? status = null, int? invoiceId = null);
    Task<(IEnumerable<EInvoiceOutbox> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        EInvoiceDocumentStatus? status,
        int? invoiceId,
        CancellationToken cancellationToken);
}

public record EInvoiceDashboardStats(
    int Pending, int Sent, int Accepted, int Rejected, int Failed, int Cancelled, int TotalThisMonth
);
