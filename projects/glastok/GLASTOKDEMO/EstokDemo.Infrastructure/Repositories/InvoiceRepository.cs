using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class InvoiceRepository : IInvoiceRepository
{
    private readonly ApplicationDbContext _context;

    public InvoiceRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Invoice?> GetByIdAsync(int id)
    {
        return await _context.Invoices
            .Include(i => i.Customer)
            .Include(i => i.SalesOrder)
            .Include(i => i.Warehouse)
            .Include(i => i.CreatedByUser)
            .FirstOrDefaultAsync(i => i.Id == id);
    }

    public async Task<Invoice?> GetByIdWithItemsAsync(int id)
        => await GetByIdWithItemsForUpdateAsync(id, CancellationToken.None);

    public async Task<Invoice?> GetByIdWithItemsAsync(int id, CancellationToken cancellationToken)
    {
        return await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.SalesOrder)
            .Include(i => i.Warehouse)
            .Include(i => i.CreatedByUser)
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
                    .ThenInclude(p => p!.StockLevels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
    }

    public async Task<Invoice?> GetByIdWithItemsForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Invoices
            .Include(i => i.Customer)
            .Include(i => i.SalesOrder)
            .Include(i => i.Warehouse)
            .Include(i => i.CreatedByUser)
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
                    .ThenInclude(p => p!.StockLevels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetItemProductIdsAsync(int invoiceId, CancellationToken cancellationToken = default) =>
        await _context.InvoiceItems
            .Where(item => item.InvoiceId == invoiceId)
            .Select(item => item.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<(IEnumerable<Invoice> Items, int TotalCount)> GetPagedAsync(
        int pageNumber, int pageSize, InvoiceStatus? status = null, int? customerId = null)
        => await GetPagedAsync(
            pageNumber,
            pageSize,
            status,
            customerId,
            CancellationToken.None);

    public async Task<(IEnumerable<Invoice> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        InvoiceStatus? status,
        int? customerId,
        CancellationToken cancellationToken)
    {
        var query = _context.Invoices.AsNoTracking();

        if (status.HasValue)
            query = query.Where(i => i.Status == status.Value);
        if (customerId.HasValue)
            query = query.Where(i => i.CustomerId == customerId.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(i => i.Customer)
            .Include(i => i.Warehouse)
            .Include(i => i.CreatedByUser)
            .OrderByDescending(i => i.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Invoice> AddAsync(Invoice invoice)
    {
        await _context.Invoices.AddAsync(invoice);
        return invoice;
    }

    public Task UpdateAsync(Invoice invoice)
    {
        _context.Invoices.Update(invoice);
        return Task.CompletedTask;
    }

    public void Delete(Invoice invoice)
    {
        _context.Invoices.Remove(invoice);
    }

    public async Task<bool> HasActiveInvoiceForOrderAsync(int salesOrderId)
    {
        // Aktif = iptal edilmemiş (Draft veya Issued). İptal edilmiş faturalar engel değildir,
        // siparişe yeniden fatura kesilebilir.
        return await _context.Invoices.AnyAsync(i =>
            i.SalesOrderId == salesOrderId && i.Status != InvoiceStatus.Cancelled);
    }

    // EŞZ-01: MAX+1 + süreç içi kilit yerine sayaç tablosu (DocumentNumberGenerator).
    public Task<string> GenerateInvoiceNumberAsync()
        => DocumentNumberGenerator.NextInvoiceNumberAsync(_context);

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.Invoices.AnyAsync(i => i.Id == id);
    }
}
