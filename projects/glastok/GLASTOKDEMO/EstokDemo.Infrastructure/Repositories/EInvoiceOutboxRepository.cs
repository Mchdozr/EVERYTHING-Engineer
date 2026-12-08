using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class EInvoiceOutboxRepository : IEInvoiceOutboxRepository
{
    private readonly ApplicationDbContext _context;

    public EInvoiceOutboxRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<EInvoiceOutbox?> GetByIdAsync(long id)
    {
        return await _context.EInvoiceOutbox
            .Include(e => e.Invoice).ThenInclude(i => i!.Customer)
            .FirstOrDefaultAsync(e => e.Id == id);
    }

    public async Task<EInvoiceOutbox?> GetByInvoiceIdAsync(int invoiceId)
    {
        return await _context.EInvoiceOutbox
            .Where(e => e.InvoiceId == invoiceId)
            .OrderByDescending(e => e.CreatedAt)
            .FirstOrDefaultAsync();
    }

    public async Task<EInvoiceOutbox?> GetByUuidAsync(Guid uuid)
    {
        return await _context.EInvoiceOutbox
            .FirstOrDefaultAsync(e => e.InvoiceUuid == uuid);
    }

    public async Task<IEnumerable<EInvoiceOutbox>> GetPendingAsync(int batchSize)
    {
        return await _context.EInvoiceOutbox
            .Include(e => e.Invoice).ThenInclude(i => i!.Customer)
            .Where(e => e.Status == EInvoiceDocumentStatus.Pending
                     && (e.NextRetryAt == null || e.NextRetryAt <= DateTime.UtcNow))
            .OrderBy(e => e.CreatedAt)
            .Take(batchSize)
            .ToListAsync();
    }

    public async Task<IEnumerable<EInvoiceOutbox>> GetByStatusAsync(EInvoiceDocumentStatus status, int batchSize)
    {
        return await _context.EInvoiceOutbox
            .Include(e => e.Invoice).ThenInclude(i => i!.Customer)
            .Where(e => e.Status == status)
            .OrderBy(e => e.SentAt ?? e.CreatedAt)
            .Take(batchSize)
            .ToListAsync();
    }

    public async Task<EInvoiceOutbox> AddAsync(EInvoiceOutbox outbox)
    {
        await _context.EInvoiceOutbox.AddAsync(outbox);
        return outbox;
    }

    public Task UpdateAsync(EInvoiceOutbox outbox)
    {
        _context.EInvoiceOutbox.Update(outbox);
        return Task.CompletedTask;
    }

    private static readonly SemaphoreSlim _seqLock = new(1, 1);

    public async Task<int> GetNextSequenceNumberAsync(int year)
    {
        await _seqLock.WaitAsync();
        try
        {
            var startOfYear = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var endOfYear = startOfYear.AddYears(1);

            var maxSeq = await _context.EInvoiceOutbox
                .Where(e => e.CreatedAt >= startOfYear && e.CreatedAt < endOfYear)
                .Select(e => (int?)e.Id)
                .CountAsync();

            return maxSeq + 1;
        }
        finally
        {
            _seqLock.Release();
        }
    }

    public async Task<EInvoiceDashboardStats> GetDashboardStatsAsync()
    {
        var now = DateTime.UtcNow;
        var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var stats = await _context.EInvoiceOutbox
            .Where(e => e.CreatedAt >= startOfMonth)
            .GroupBy(_ => 1)
            .Select(g => new EInvoiceDashboardStats(
                g.Count(e => e.Status == EInvoiceDocumentStatus.Pending),
                g.Count(e => e.Status == EInvoiceDocumentStatus.Sent),
                g.Count(e => e.Status == EInvoiceDocumentStatus.Accepted),
                g.Count(e => e.Status == EInvoiceDocumentStatus.Rejected),
                g.Count(e => e.Status == EInvoiceDocumentStatus.Failed),
                g.Count(e => e.Status == EInvoiceDocumentStatus.Cancelled),
                g.Count()
            ))
            .FirstOrDefaultAsync();

        return stats ?? new EInvoiceDashboardStats(0, 0, 0, 0, 0, 0, 0);
    }

    public async Task<(IEnumerable<EInvoiceOutbox> Items, int TotalCount)> GetPagedAsync(
        int pageNumber, int pageSize, EInvoiceDocumentStatus? status = null, int? invoiceId = null)
        => await GetPagedAsync(
            pageNumber,
            pageSize,
            status,
            invoiceId,
            CancellationToken.None);

    public async Task<(IEnumerable<EInvoiceOutbox> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        EInvoiceDocumentStatus? status,
        int? invoiceId,
        CancellationToken cancellationToken)
    {
        var query = _context.EInvoiceOutbox.AsNoTracking();

        if (status.HasValue)
            query = query.Where(e => e.Status == status.Value);
        if (invoiceId.HasValue)
            query = query.Where(e => e.InvoiceId == invoiceId.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(e => e.Invoice).ThenInclude(i => i!.Customer)
            .OrderByDescending(e => e.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
