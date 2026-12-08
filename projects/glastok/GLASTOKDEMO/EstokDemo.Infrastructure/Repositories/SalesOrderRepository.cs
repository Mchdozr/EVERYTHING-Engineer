using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class SalesOrderRepository : ISalesOrderRepository
{
    private readonly ApplicationDbContext _context;

    public SalesOrderRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<SalesOrder?> GetByIdAsync(int id)
    {
        return await _context.SalesOrders
            .Include(o => o.Customer)
            .Include(o => o.Warehouse)
            .Include(o => o.CreatedByUser)
            .FirstOrDefaultAsync(o => o.Id == id);
    }

    public async Task<SalesOrder?> GetByIdWithItemsAsync(int id)
        => await GetByIdWithItemsForUpdateAsync(id, CancellationToken.None);

    public async Task<SalesOrder?> GetByIdWithItemsAsync(int id, CancellationToken cancellationToken)
    {
        return await _context.SalesOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Warehouse)
            .Include(o => o.CreatedByUser)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.StockLevels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public async Task<SalesOrder?> GetByIdWithItemsForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.SalesOrders
            .Include(o => o.Customer)
            .Include(o => o.Warehouse)
            .Include(o => o.CreatedByUser)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.StockLevels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetItemProductIdsAsync(int orderId, CancellationToken cancellationToken = default) =>
        await _context.SalesOrderItems
            .Where(item => item.SalesOrderId == orderId)
            .Select(item => item.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetConfirmedOrderNumbersReservingAsync(
        int productId,
        int warehouseId,
        CancellationToken cancellationToken = default) =>
        await _context.SalesOrders
            .AsNoTracking()
            .Where(order => order.Status == OrderStatus.Confirmed
                && order.WarehouseId == warehouseId
                && order.Items.Any(item => item.ProductId == productId))
            .OrderBy(order => order.Id)
            .Select(order => order.OrderNumber)
            .ToListAsync(cancellationToken);

    public async Task<(IEnumerable<SalesOrder> Items, int TotalCount)> GetPagedAsync(
        int pageNumber, int pageSize, OrderStatus? status = null, int? customerId = null)
        => await GetPagedAsync(
            pageNumber,
            pageSize,
            status,
            customerId,
            CancellationToken.None);

    public async Task<(IEnumerable<SalesOrder> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        OrderStatus? status,
        int? customerId,
        CancellationToken cancellationToken)
    {
        var query = _context.SalesOrders.AsNoTracking();

        if (status.HasValue)
            query = query.Where(o => o.Status == status.Value);
        if (customerId.HasValue)
            query = query.Where(o => o.CustomerId == customerId.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(o => o.Customer)
            .Include(o => o.CreatedByUser)
            .OrderByDescending(o => o.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<SalesOrder> AddAsync(SalesOrder order)
    {
        await _context.SalesOrders.AddAsync(order);
        return order;
    }

    public Task UpdateAsync(SalesOrder order)
    {
        _context.SalesOrders.Update(order);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetPendingDraftQuantitiesByWarehouseForProductAsync(
        int productId, int? excludeSalesOrderId = null)
    {
        var query =
            from i in _context.SalesOrderItems.AsNoTracking()
            join o in _context.SalesOrders.AsNoTracking() on i.SalesOrderId equals o.Id
            where i.ProductId == productId
                  && o.Status == OrderStatus.Draft
                  && o.WarehouseId != null
            select new { i, o };

        if (excludeSalesOrderId.HasValue)
            query = query.Where(x => x.o.Id != excludeSalesOrderId.Value);

        var rows = await query
            .GroupBy(x => x.o.WarehouseId!.Value)
            .Select(g => new { WarehouseId = g.Key, Qty = g.Sum(x => x.i.Quantity) })
            .ToListAsync();

        return rows.ToDictionary(r => r.WarehouseId, r => r.Qty);
    }

    // EŞZ-01: MAX+1 + süreç içi kilit yerine sayaç tablosu (DocumentNumberGenerator).
    public Task<string> GenerateOrderNumberAsync()
        => DocumentNumberGenerator.NextOrderNumberAsync(_context);

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.SalesOrders.AnyAsync(o => o.Id == id);
    }
}
