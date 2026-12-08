using System.Data;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Interfaces;
using EstokDemo.Core;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EstokDemo.Infrastructure.Repositories;

public class StockMovementRepository : IStockMovementRepository, IStockMovementReportRepository
{
    private readonly ApplicationDbContext _context;

    public StockMovementRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<StockMovement?> GetByIdAsync(int id)
    {
        return await _context.StockMovements
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.User)
            .FirstOrDefaultAsync(sm => sm.Id == id);
    }

    public async Task<IEnumerable<StockMovement>> GetAllAsync()
    {
        return await _context.StockMovements
            .AsNoTracking()
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.User)
            .OrderByDescending(sm => sm.Date)
            .ToListAsync();
    }

    public async Task<(IEnumerable<StockMovement> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        int? productId = null,
        int? warehouseId = null,
        MovementType? movementType = null,
        DateTime? startDate = null,
        DateTime? endDate = null)
        => await GetPagedAsync(
            pageNumber,
            pageSize,
            productId,
            warehouseId,
            movementType,
            startDate,
            endDate,
            CancellationToken.None);

    public async Task<(IEnumerable<StockMovement> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        int? productId,
        int? warehouseId,
        MovementType? movementType,
        DateTime? startDate,
        DateTime? endDate,
        CancellationToken cancellationToken)
    {
        var query = _context.StockMovements.AsNoTracking();

        if (productId.HasValue)
            query = query.Where(sm => sm.ProductId == productId.Value);

        if (warehouseId.HasValue)
            // Hem kaynak hem hedef depoyu yakala (transfer hareketleri için)
            query = query.Where(sm => sm.WarehouseId == warehouseId.Value
                || sm.DestinationWarehouseId == warehouseId.Value);

        if (movementType.HasValue)
            query = query.Where(sm => sm.MovementType == movementType.Value);

        if (startDate.HasValue)
            query = query.Where(sm => sm.Date >= startDate.Value);

        if (endDate.HasValue)
        {
            // endDate gunluk gunun tamamini kapsasin (kullanici 30 Nisan derse 30 Nisan 23:59'a kadar dahil).
            var endExclusive = endDate.Value.Date.AddDays(1);
            query = query.Where(sm => sm.Date < endExclusive);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(sm => sm.Date)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.DestinationWarehouse)
            .Include(sm => sm.User)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IEnumerable<StockMovement>> GetByProductIdAsync(int productId)
    {
        return await _context.StockMovements
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.User)
            .Where(sm => sm.ProductId == productId)
            .OrderByDescending(sm => sm.Date)
            .ToListAsync();
    }

    public async Task<IEnumerable<StockMovement>> GetByWarehouseIdAsync(int warehouseId)
    {
        return await _context.StockMovements
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.User)
            .Where(sm => sm.WarehouseId == warehouseId)
            .OrderByDescending(sm => sm.Date)
            .ToListAsync();
    }

    public async Task<IEnumerable<StockMovement>> GetByDateRangeAsync(DateTime startDateInput, DateTime endDateInput)
    {
        var startDate = startDateInput.Date;
        var endExclusive = endDateInput.Date.AddDays(1); // gun sonu dahil
        return await _context.StockMovements
            .Include(sm => sm.Product)
                .ThenInclude(p => p!.Unit)
            .Include(sm => sm.Warehouse)
            .Include(sm => sm.User)
            .Where(sm => sm.Date >= startDate && sm.Date < endExclusive)
            .OrderByDescending(sm => sm.Date)
            .ToListAsync();
    }

    public async Task<StockMovement> AddAsync(StockMovement stockMovement)
    {
        await _context.StockMovements.AddAsync(stockMovement);
        return stockMovement;
    }

    public Task UpdateAsync(StockMovement stockMovement)
    {
        _context.StockMovements.Update(stockMovement);
        return Task.CompletedTask;
    }

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.StockMovements.AnyAsync(sm => sm.Id == id);
    }

    // ==================== SPECIFICATION PATTERN IMPLEMENTATION ====================
    // Specification pattern ile esnek sorgu desteği

    /// <summary>
    /// Specification'a uyan tek stok hareketi döner
    /// </summary>
    public async Task<StockMovement?> FindOneAsync(ISpecification<StockMovement> spec)
    {
        return await ApplySpecification(spec).FirstOrDefaultAsync();
    }

    /// <summary>
    /// Specification'a uyan tüm stok hareketlerini döner
    /// Kullanım örneği: FindAsync(new StockMovementsByProductSpecification(productId))
    /// </summary>
    public async Task<IEnumerable<StockMovement>> FindAsync(ISpecification<StockMovement> spec)
    {
        return await ApplySpecification(spec).ToListAsync();
    }

    /// <summary>
    /// Specification'a uyan stok hareketi sayısını döner
    /// Sayfalama için toplam kayıt sayısı hesaplamasında kullanılır
    /// </summary>
    public async Task<int> CountAsync(ISpecification<StockMovement> spec)
    {
        return await ApplySpecification(spec).CountAsync();
    }

    /// <summary>
    /// Specification'ı IQueryable'a uygular
    /// SpecificationEvaluator ile WHERE, INCLUDE, ORDER BY, PAGING işlemlerini ekler
    /// </summary>
    private IQueryable<StockMovement> ApplySpecification(ISpecification<StockMovement> spec)
    {
        return SpecificationEvaluator<StockMovement>.GetQuery(_context.StockMovements.AsQueryable(), spec);
    }

    // ==================== REPORT METHODS ====================
    //
    // FON-11: satış miktarı ve tutarı kesilmiş (Issued) satış faturası satırlarından gelir —
    // iskonto sonrası, KDV hariç (LineTotal - VatAmount). Manuel "Çıkış" hareketi satış sayılmaz;
    // liste fiyatı değişince geçmiş dönem rakamları değişmez. Gün kovaları işletme takvim günüdür (varsayılan Türkiye).

    public async Task<IReadOnlyList<SalesTrendReportDto>> GetSalesTrendsAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default)
    {
        var (fromUtc, toUtc) = TurkeyTime.DayRangeToUtc(startDate, endDate);
        var offsetMinutes = TurkeyTime.UtcOffsetMinutes; // ÜRN-04: işletme saat dilimi

        // PRF-04: gün başına tek satır (en fazla 366). Önceden ürün × gün satırları sayfalamasız
        // dönüyordu (büyük veride 24 MB); ürün bazlı kırılım "En Çok Satanlar" raporunda.
        var movementDays = await TrendMovements(fromUtc, toUtc)
            .GroupBy(sm => sm.Date.AddMinutes(offsetMinutes).Date)
            .Select(g => new
            {
                Day = g.Key,
                Count = g.Count(),
                InQuantity = g.Sum(sm => sm.MovementType == MovementType.In ? sm.Quantity : 0),
                OutQuantity = g.Sum(sm => sm.MovementType == MovementType.In ? 0 : sm.Quantity)
            })
            .ToDictionaryAsync(row => row.Day, cancellationToken);

        var salesDays = await IssuedSalesLines(fromUtc, toUtc)
            .GroupBy(line => line.IssueDate.AddMinutes(offsetMinutes).Date)
            .Select(g => new
            {
                Day = g.Key,
                Quantity = g.Sum(line => line.Quantity),
                Amount = g.Sum(line => line.NetAmount),
                InvoiceCount = g.Select(line => line.InvoiceId).Distinct().Count()
            })
            .ToDictionaryAsync(row => row.Day, cancellationToken);

        return movementDays.Keys
            .Union(salesDays.Keys)
            .Order()
            .Select(day =>
            {
                movementDays.TryGetValue(day, out var movement);
                salesDays.TryGetValue(day, out var sale);
                return new SalesTrendReportDto
                {
                    Date = day,
                    TotalMovements = movement?.Count ?? 0,
                    InQuantity = movement?.InQuantity ?? 0,
                    OutQuantity = movement?.OutQuantity ?? 0,
                    TotalQuantity = sale?.Quantity ?? 0,
                    TotalValue = sale?.Amount ?? 0m,
                    InvoiceCount = sale?.InvoiceCount ?? 0
                };
            })
            .ToList();
    }

    public async Task<IReadOnlyList<TopSellingProductDto>> GetTopSellingProductsAsync(
        DateTime startDate,
        DateTime endDate,
        int top,
        CancellationToken cancellationToken = default)
    {
        var (fromUtc, toUtc) = TurkeyTime.DayRangeToUtc(startDate, endDate);

        var sales = IssuedSalesLines(fromUtc, toUtc)
            .GroupBy(line => line.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                TotalSold = g.Sum(line => line.Quantity),
                TotalRevenue = g.Sum(line => line.NetAmount),
                LineCount = g.Count()
            });

        var rows = await (
                from product in _context.Products.AsNoTracking()
                where product.IsActive
                join sale in sales on product.Id equals sale.ProductId
                select new
                {
                    sale.ProductId,
                    product.Code,
                    ProductName = product.Name,
                    CategoryName = product.Category != null ? product.Category.Name : null,
                    sale.TotalSold,
                    sale.TotalRevenue,
                    sale.LineCount
                })
            .OrderByDescending(row => row.TotalSold)
            .ThenBy(row => row.ProductId)
            .Take(top)
            .ToListAsync(cancellationToken);

        return rows.Select(row => new TopSellingProductDto
            {
                ProductId = row.ProductId,
                ProductCode = row.Code.Value,
                ProductName = row.ProductName,
                CategoryName = row.CategoryName,
                TotalSold = row.TotalSold,
                TotalRevenue = row.TotalRevenue,
                MovementCount = row.LineCount
            })
            .ToList();
    }

    public async Task<PagedResultDto<ProfitabilityReportDto>> GetProfitabilityReportAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        IDbContextTransaction? transaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            var isolationLevel = IsSqliteProvider()
                ? IsolationLevel.Serializable
                : IsolationLevel.RepeatableRead;
            transaction = await _context.Database.BeginTransactionAsync(
                isolationLevel,
                cancellationToken);
        }

        try
        {
            var query = BuildProfitabilityQuery();
            var totalCount = await query.CountAsync(cancellationToken);
            var pageQuery = BuildProfitabilityPageQuery(query, pageNumber, pageSize);
            var rows = await pageQuery.ToListAsync(cancellationToken);

            var result = new PagedResultDto<ProfitabilityReportDto>
            {
                Items = rows.Select(row => new ProfitabilityReportDto
                {
                    ProductId = row.ProductId,
                    ProductCode = row.Code.Value,
                    ProductName = row.ProductName,
                    CategoryName = row.CategoryName,
                    UnitPrice = row.UnitPrice,
                    TotalSold = row.TotalSold,
                    TotalRevenue = row.TotalRevenue,
                    AveragePrice = row.TotalSold > 0 ? Math.Round(row.TotalRevenue / row.TotalSold, 2) : 0,
                    CurrentStock = row.StockQuantity,
                    StockValue = row.StockQuantity * row.UnitPrice
                }).ToList(),
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return result;
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    internal IQueryable<ProfitabilityQueryRow> BuildProfitabilityQuery()
    {
        // PRF-03: satışlar tek GROUP BY ile toplanıp ürünlere LEFT JOIN edilir. Önceki sorgu ürün
        // başına ilişkili alt sorgu çalıştırıyordu (10 bin ürün / 1 milyon harekette 12,7 sn).
        var sales = IssuedSalesLines()
            .GroupBy(line => line.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                TotalSold = g.Sum(line => line.Quantity),
                TotalRevenue = g.Sum(line => line.NetAmount)
            });

        return
            from product in _context.Products.AsNoTracking()
            where product.IsActive
            join sale in sales on product.Id equals sale.ProductId into productSales
            from sale in productSales.DefaultIfEmpty()
            select new ProfitabilityQueryRow
            {
                ProductId = product.Id,
                Code = product.Code,
                ProductName = product.Name,
                CategoryName = product.Category != null ? product.Category.Name : null,
                UnitPrice = product.UnitPriceAmount,
                TotalSold = (decimal?)sale.TotalSold ?? 0,
                TotalRevenue = (decimal?)sale.TotalRevenue ?? 0m,
                StockQuantity = product.StockQuantity
            };
    }

    internal IQueryable<ProfitabilityQueryRow> BuildProfitabilityPageQuery(
        IQueryable<ProfitabilityQueryRow> query,
        int pageNumber,
        int pageSize)
    {
        // SQLite ORDER BY'da decimal desteklemez; yalnızca test sağlayıcısında double'a çevrilir.
        var ordered = IsSqliteProvider()
            ? query.OrderByDescending(row => (double)row.TotalRevenue)
            : query.OrderByDescending(row => row.TotalRevenue);

        return ordered
            .ThenBy(row => row.ProductId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize);
    }

    private IQueryable<StockMovement> TrendMovements(DateTime fromUtc, DateTime toUtc) =>
        _context.StockMovements
            .AsNoTracking()
            .Where(sm => sm.Date >= fromUtc && sm.Date < toUtc
                && (sm.MovementType == MovementType.In
                    || sm.MovementType == MovementType.Out
                    || sm.MovementType == MovementType.Sale));

    /// <summary>Kesilmiş satış faturalarının satırları; aralık verilirse fatura tarihine göre süzülür.</summary>
    private IQueryable<SalesLineRow> IssuedSalesLines(DateTime? fromUtc = null, DateTime? toUtc = null)
    {
        // Süzme join'den sonra: filtreli tabloya join, EF'te tüm sütunlu alt sorgu üretir.
        var lines =
            from item in _context.InvoiceItems.AsNoTracking()
            join invoice in _context.Invoices.AsNoTracking() on item.InvoiceId equals invoice.Id
            where invoice.Status == InvoiceStatus.Issued && invoice.Type == InvoiceType.Sales
            select new SalesLineRow
            {
                InvoiceId = item.InvoiceId,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                NetAmount = item.LineTotal - item.VatAmount,
                IssueDate = invoice.IssueDate
            };
        if (fromUtc is { } rangeStart && toUtc is { } rangeEnd)
            lines = lines.Where(line => line.IssueDate >= rangeStart && line.IssueDate < rangeEnd);

        return lines;
    }

    private bool IsSqliteProvider() =>
        string.Equals(
            _context.Database.ProviderName,
            "Microsoft.EntityFrameworkCore.Sqlite",
            StringComparison.Ordinal);
}

internal sealed class ProfitabilityQueryRow
{
    public int ProductId { get; init; }
    public required EstokDemo.Core.Domain.ValueObjects.ProductCode Code { get; init; }
    public required string ProductName { get; init; }
    public string? CategoryName { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal TotalSold { get; init; }
    public decimal TotalRevenue { get; init; }
    public decimal StockQuantity { get; init; }
}

internal sealed class SalesLineRow
{
    public int InvoiceId { get; init; }
    public int ProductId { get; init; }
    public decimal Quantity { get; init; }
    public decimal NetAmount { get; init; }
    public DateTime IssueDate { get; init; }
}
