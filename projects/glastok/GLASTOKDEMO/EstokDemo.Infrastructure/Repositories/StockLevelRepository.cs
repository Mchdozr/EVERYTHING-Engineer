using EstokDemo.Application.DTOs;
using EstokDemo.Application.Interfaces;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Runtime.CompilerServices;
using EstokDemo.Core;

namespace EstokDemo.Infrastructure.Repositories;

public class StockLevelRepository : IStockLevelRepository, IStockLevelReportRepository
{
    private readonly ApplicationDbContext _context;

    public StockLevelRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<StockLevel?> GetByProductAndWarehouseAsync(int productId, int warehouseId)
    {
        return await _context.StockLevels
            .Include(sl => sl.Product)
            .Include(sl => sl.Warehouse)
            .FirstOrDefaultAsync(sl => sl.ProductId == productId && sl.WarehouseId == warehouseId);
    }

    public async Task<IEnumerable<StockLevel>> GetByProductIdAsync(int productId)
    {
        return await _context.StockLevels
            .Include(sl => sl.Product)
            .Include(sl => sl.Warehouse)
            .Where(sl => sl.ProductId == productId)
            .ToListAsync();
    }

    public async Task<IEnumerable<StockLevel>> GetByWarehouseIdAsync(int warehouseId)
    {
        return await _context.StockLevels
            .Include(sl => sl.Product)
            .Include(sl => sl.Warehouse)
            .Where(sl => sl.WarehouseId == warehouseId)
            .ToListAsync();
    }

    public async Task<IEnumerable<StockLevel>> GetAllStockLevelsWithDetailsAsync()
    {
        return await _context.StockLevels
            .Include(sl => sl.Product)
            .ThenInclude(p => p!.Category)
            .Include(sl => sl.Warehouse)
            // Audit High #2: soft-delete edilmiş (IsActive=false) depoların öksüz stok
            // satırları raporlara sızıp depo listesiyle çelişiyordu. Pasif depoları hariç tut.
            .Where(sl => sl.Product != null && sl.Warehouse != null && sl.Warehouse.IsActive)
            .ToListAsync();
    }

    public async Task<IEnumerable<StockLevel>> GetLowStockLevelsAsync()
    {
        return await _context.StockLevels
            .Include(sl => sl.Product)
            .ThenInclude(p => p!.Category)
            .Include(sl => sl.Warehouse)
            .Where(sl => sl.Product != null && sl.Warehouse != null && sl.Warehouse.IsActive
                && sl.Product.MinStockLevel > 0 && sl.Quantity < sl.Product.MinStockLevel)
            .ToListAsync();
    }

    public async Task<(IEnumerable<StockLevel> Items, int TotalCount)> GetAllStockLevelsWithDetailsPagedAsync(int pageNumber, int pageSize)
    {
        var query = _context.StockLevels
            .Include(sl => sl.Product)
            .ThenInclude(p => p!.Category)
            .Include(sl => sl.Warehouse)
            // Audit High #2: pasif (soft-deleted) depoların öksüz stok satırlarını hariç tut.
            .Where(sl => sl.Product != null && sl.Warehouse != null && sl.Warehouse.IsActive);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(sl => sl.ProductId)
            .ThenBy(sl => sl.WarehouseId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<(IEnumerable<StockLevel> Items, int TotalCount)> GetLowStockLevelsPagedAsync(int pageNumber, int pageSize)
    {
        var query = _context.StockLevels
            .Include(sl => sl.Product)
            .ThenInclude(p => p!.Category)
            .Include(sl => sl.Warehouse)
            // Audit High #2: pasif (soft-deleted) depoların öksüz stok satırlarını hariç tut.
            .Where(sl => sl.Product != null && sl.Warehouse != null && sl.Warehouse.IsActive
                && sl.Product.MinStockLevel > 0 && sl.Quantity < sl.Product.MinStockLevel);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(sl => sl.Quantity)
            .ThenBy(sl => sl.ProductId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<StockLevel> AddOrUpdateAsync(StockLevel stockLevel)
    {
        // SaveChanges UnitOfWork tarafindan yonetilecek — dis transaction icinde repo'nun
        // kendi commit'ini cagirmasi partial-commit / inconsistent state riski yaratiyordu.
        var existing = await GetByProductAndWarehouseAsync(stockLevel.ProductId, stockLevel.WarehouseId);

        if (existing != null)
        {
            // Reservation invariant guard: SetQuantity ReservedQuantity'yi kontrol etmiyordu —
            // import/manuel guncellemede Quantity ReservedQuantity'in altina inerse
            // AvailableQuantity negatif kalip sonraki tum rezervasyonlari kiriyordu.
            if (stockLevel.Quantity < existing.ReservedQuantity)
            {
                throw new InvalidOperationException(
                    $"Stok miktari rezerve edilmis miktarin altina inemez. " +
                    $"Rezerve: {existing.ReservedQuantity}, Talep: {stockLevel.Quantity}. " +
                    $"Once rezervasyonlari serbest birakin.");
            }
            existing.SetQuantity(stockLevel.Quantity);
            return existing;
        }

        stockLevel.LastUpdated = DateTime.UtcNow;
        await _context.StockLevels.AddAsync(stockLevel);
        return stockLevel;
    }

    public async Task UpdateQuantityAsync(int productId, int warehouseId, decimal quantity)
    {
        // SaveChanges UoW'a birakildi — bkz. AddOrUpdateAsync.
        var stockLevel = await GetByProductAndWarehouseAsync(productId, warehouseId);

        if (stockLevel != null)
        {
            // Reservation invariant guard: bkz. AddOrUpdateAsync.
            if (quantity < stockLevel.ReservedQuantity)
            {
                throw new InvalidOperationException(
                    $"Stok miktari rezerve edilmis miktarin altina inemez. " +
                    $"Rezerve: {stockLevel.ReservedQuantity}, Talep: {quantity}. " +
                    $"Once rezervasyonlari serbest birakin.");
            }
            stockLevel.SetQuantity(quantity);
        }
        else
        {
            var newStockLevel = StockLevel.Create(productId, warehouseId, quantity);
            await _context.StockLevels.AddAsync(newStockLevel);
        }
    }

    // ==================== REPORT METHODS ====================

    public async Task<PagedResultDto<StockReportDto>> GetStockLevelsAsync(
        int pageNumber,
        int pageSize,
        int? warehouseId,
        string? search,
        CancellationToken cancellationToken)
    {
        var query = _context.StockLevels
            .AsNoTracking()
            .Where(sl => sl.Product != null && sl.Product.IsActive
                && sl.Warehouse != null && sl.Warehouse.IsActive);

        if (warehouseId.HasValue)
            query = query.Where(sl => sl.WarehouseId == warehouseId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var code = term.Length <= 50 ? ProductCode.Create(term) : null;
            query = query.Where(sl => sl.Product!.Name.Contains(term)
                || sl.Warehouse!.Name.Contains(term)
                || code != null && sl.Product.Code == code);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(sl => sl.Product!.Name)
            .ThenBy(sl => sl.ProductId)
            .ThenBy(sl => sl.WarehouseId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(sl => new
            {
                sl.ProductId,
                sl.Product!.Code,
                ProductName = sl.Product.Name,
                sl.WarehouseId,
                WarehouseName = sl.Warehouse!.Name,
                sl.Quantity,
                sl.Product.MinStockLevel
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<StockReportDto>
        {
            Items = rows.Select(row => new StockReportDto
            {
                ProductId = row.ProductId,
                ProductCode = row.Code.Value,
                ProductName = row.ProductName,
                WarehouseId = row.WarehouseId,
                WarehouseName = row.WarehouseName,
                Quantity = row.Quantity,
                MinStockLevel = row.MinStockLevel,
                IsLowStock = StockThreshold.IsLow(row.Quantity, row.MinStockLevel)
            }).ToList(),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async IAsyncEnumerable<StockReportDto> StreamStockLevelsAsync(
        int? warehouseId,
        string? search,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var query = _context.StockLevels
            .AsNoTracking()
            .Where(sl => sl.Product != null && sl.Product.IsActive
                && sl.Warehouse != null && sl.Warehouse.IsActive);

        if (warehouseId.HasValue)
            query = query.Where(sl => sl.WarehouseId == warehouseId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var code = term.Length <= 50 ? ProductCode.Create(term) : null;
            query = query.Where(sl => sl.Product!.Name.Contains(term)
                || sl.Warehouse!.Name.Contains(term)
                || code != null && sl.Product.Code == code);
        }

        var rows = query
            .OrderBy(sl => sl.Product!.Name)
            .ThenBy(sl => sl.ProductId)
            .ThenBy(sl => sl.WarehouseId)
            .Select(sl => new
            {
                sl.ProductId,
                sl.Product!.Code,
                ProductName = sl.Product.Name,
                sl.WarehouseId,
                WarehouseName = sl.Warehouse!.Name,
                sl.Quantity,
                sl.Product.MinStockLevel
            })
            .AsAsyncEnumerable();

        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            yield return new StockReportDto
            {
                ProductId = row.ProductId,
                ProductCode = row.Code.Value,
                ProductName = row.ProductName,
                WarehouseId = row.WarehouseId,
                WarehouseName = row.WarehouseName,
                Quantity = row.Quantity,
                MinStockLevel = row.MinStockLevel,
                IsLowStock = StockThreshold.IsLow(row.Quantity, row.MinStockLevel)
            };
        }
    }

    public async Task<PagedResultDto<LowStockReportDto>> GetLowStockAsync(
        int pageNumber,
        int pageSize,
        int? warehouseId,
        string? search,
        CancellationToken cancellationToken)
    {
        var stockLevelQuery = _context.StockLevels
            .AsNoTracking()
            .Where(sl => sl.Product != null && sl.Product.IsActive
                && sl.Warehouse != null && sl.Warehouse.IsActive
                // StockThreshold.IsLow ile aynı koşul (FON-12)
                && sl.Product.MinStockLevel > 0 && sl.Quantity < sl.Product.MinStockLevel
                && (!warehouseId.HasValue || sl.WarehouseId == warehouseId.Value));
        var missingProductQuery = _context.Products
            .AsNoTracking()
            .Where(p => p.IsActive
                && p.MinStockLevel > 0
                && (warehouseId.HasValue || p.StockQuantity < p.MinStockLevel)
                && !_context.StockLevels.Any(sl => sl.ProductId == p.Id
                    && sl.Warehouse != null && sl.Warehouse.IsActive
                    && (!warehouseId.HasValue || sl.WarehouseId == warehouseId.Value))
                && (!warehouseId.HasValue || _context.Warehouses.Any(w =>
                    w.Id == warehouseId.Value && w.IsActive)));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var code = term.Length <= 50 ? ProductCode.Create(term) : null;
            stockLevelQuery = stockLevelQuery.Where(sl => sl.Product!.Name.Contains(term)
                || sl.Warehouse!.Name.Contains(term)
                || code != null && sl.Product.Code == code);
            missingProductQuery = missingProductQuery.Where(p => p.Name.Contains(term)
                || code != null && p.Code == code);
        }

        var stockRows = stockLevelQuery
            .Select(sl => new
            {
                sl.ProductId,
                sl.Product!.Code,
                ProductName = sl.Product.Name,
                CategoryName = sl.Product.Category != null ? sl.Product.Category.Name : null,
                WarehouseId = (int?)sl.WarehouseId,
                WarehouseName = sl.Warehouse!.Name,
                CurrentStock = sl.Quantity,
                sl.Product.MinStockLevel,
                Deficit = sl.Product.MinStockLevel - sl.Quantity
            });

        var missingRows = missingProductQuery
            .Select(p => new
            {
                ProductId = p.Id,
                p.Code,
                ProductName = p.Name,
                CategoryName = p.Category != null ? p.Category.Name : null,
                WarehouseId = warehouseId ?? _context.Warehouses
                    .Where(w => w.IsActive)
                    .OrderBy(w => w.Id)
                    .Select(w => (int?)w.Id)
                    .FirstOrDefault(),
                WarehouseName = _context.Warehouses
                    .Where(w => w.IsActive && (!warehouseId.HasValue || w.Id == warehouseId.Value))
                    .OrderBy(w => w.Id)
                    .Select(w => w.Name)
                    .FirstOrDefault() ?? "Depo Yok",
                CurrentStock = warehouseId.HasValue ? 0 : p.StockQuantity,
                p.MinStockLevel,
                Deficit = p.MinStockLevel - (warehouseId.HasValue ? 0 : p.StockQuantity)
            });

        var query = stockRows.Concat(missingRows);

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(row => row.Deficit)
            .ThenBy(row => row.ProductId)
            .ThenBy(row => row.WarehouseId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResultDto<LowStockReportDto>
        {
            Items = rows.Select(row => new LowStockReportDto
            {
                ProductId = row.ProductId,
                ProductCode = row.Code.Value,
                ProductName = row.ProductName,
                CategoryName = row.CategoryName,
                WarehouseId = row.WarehouseId,
                WarehouseName = row.WarehouseName,
                CurrentStock = row.CurrentStock,
                MinStockLevel = row.MinStockLevel,
                Deficit = row.Deficit
            }).ToList(),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<PagedResultDto<StockAgingReportDto>> GetStockAgingReportAsync(
        int pageNumber,
        int pageSize,
        int newStockDays,
        int mediumStockDays,
        int oldStockDays,
        int? warehouseId,
        CancellationToken cancellationToken)
    {
        var movementEvents = _context.StockMovements
            .AsNoTracking()
            .Select(m => new
            {
                m.ProductId,
                m.WarehouseId,
                InDate = m.MovementType == MovementType.In
                    || m.MovementType == MovementType.Return
                    || m.MovementType == MovementType.Adjustment && m.QuantityDelta > 0
                        ? (DateTime?)m.Date : null,
                OutDate = m.MovementType == MovementType.Out
                    || m.MovementType == MovementType.Sale
                    || m.MovementType == MovementType.Transfer
                    || m.MovementType == MovementType.Adjustment && m.QuantityDelta < 0
                        ? (DateTime?)m.Date : null
            })
            .Concat(_context.StockMovements
                .AsNoTracking()
                .Where(m => m.MovementType == MovementType.Transfer
                    && m.DestinationWarehouseId.HasValue)
                .Select(m => new
                {
                    m.ProductId,
                    WarehouseId = m.DestinationWarehouseId!.Value,
                    InDate = (DateTime?)m.Date,
                    OutDate = (DateTime?)null
                }));

        var query = _context.StockLevels
            .AsNoTracking()
            .Where(sl => sl.Quantity > 0 && sl.Product != null && sl.Product.IsActive
                && sl.Warehouse != null && sl.Warehouse.IsActive
                && (!warehouseId.HasValue || sl.WarehouseId == warehouseId.Value))
            .Select(sl => new
            {
                sl.ProductId,
                sl.Product!.Code,
                ProductName = sl.Product.Name,
                sl.WarehouseId,
                WarehouseName = sl.Warehouse!.Name,
                sl.Quantity,
                LastInDate = movementEvents
                    .Where(e => e.ProductId == sl.ProductId && e.WarehouseId == sl.WarehouseId)
                    .Max(e => e.InDate),
                LastOutDate = movementEvents
                    .Where(e => e.ProductId == sl.ProductId && e.WarehouseId == sl.WarehouseId)
                    .Max(e => e.OutDate)
            });

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(row => row.LastInDate == null)
            .ThenBy(row => row.LastInDate)
            .ThenBy(row => row.ProductId)
            .ThenBy(row => row.WarehouseId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var today = TurkeyTime.TodayForReports;

        return new PagedResultDto<StockAgingReportDto>
        {
            Items = rows.Select(row =>
            {
                var days = row.LastInDate.HasValue
                    ? Math.Max(0, (int)(today - TurkeyTime.UtcToTurkey(row.LastInDate.Value).Date).TotalDays)
                    : 0;
                return new StockAgingReportDto
                {
                    ProductId = row.ProductId,
                    ProductCode = row.Code.Value,
                    ProductName = row.ProductName,
                    WarehouseId = row.WarehouseId,
                    WarehouseName = row.WarehouseName,
                    Quantity = row.Quantity,
                    LastInDate = row.LastInDate,
                    LastOutDate = row.LastOutDate,
                    DaysInStock = days,
                    AgingCategory = days < newStockDays ? "Yeni"
                        : days < mediumStockDays ? "Orta"
                        : days < oldStockDays ? "Eski" : "Çok Eski"
                };
            }).ToList(),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }
}

