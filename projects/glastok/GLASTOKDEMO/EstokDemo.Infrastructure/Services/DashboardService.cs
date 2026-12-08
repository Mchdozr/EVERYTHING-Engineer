using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace EstokDemo.Infrastructure.Services;

public sealed class DashboardService : IDashboardService
{
    private const int LowStockTake = 5;
    private const int RecentMovementTake = 10;
    private const int ChartWarehouseTake = 8;
    private const int ChartMovementTake = 50;

    private readonly ApplicationDbContext context;

    public DashboardService(ApplicationDbContext context)
    {
        this.context = context;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(
        DashboardPermissions permissions,
        CancellationToken cancellationToken = default)
    {
        var result = new DashboardSummaryDto();

        if (permissions.CanViewProducts || permissions.CanViewWarehouses || permissions.CanViewCategories)
        {
            var counts = await GetCountsAsync(permissions, cancellationToken);
            result.ProductCount = counts.ProductCount;
            result.WarehouseCount = counts.WarehouseCount;
            result.CategoryCount = counts.CategoryCount;
        }

        if (permissions.CanViewReports)
        {
            result.LowStock = await GetLowStockAsync(cancellationToken);
        }

        if (permissions.CanViewStockMovements)
        {
            result.RecentMovements = await GetRecentMovementsAsync(cancellationToken);
            result.WarehouseMovements = await GetWarehouseMovementsAsync(cancellationToken);
        }

        return result;
    }

    private async Task<DashboardCountProjection> GetCountsAsync(
        DashboardPermissions permissions,
        CancellationToken cancellationToken)
    {
        var sql = new StringBuilder("SELECT ");
        sql.Append(permissions.CanViewProducts
            ? "(SELECT COUNT(*) FROM Products WHERE IsActive = 1)"
            : "CAST(NULL AS int)");
        sql.Append(" AS ProductCount, ");
        sql.Append(permissions.CanViewWarehouses
            ? "(SELECT COUNT(*) FROM Warehouses WHERE IsActive = 1)"
            : "CAST(NULL AS int)");
        sql.Append(" AS WarehouseCount, ");
        sql.Append(permissions.CanViewCategories
            ? "(SELECT COUNT(*) FROM Categories WHERE IsActive = 1)"
            : "CAST(NULL AS int)");
        sql.Append(" AS CategoryCount");

        return await context.Database
            .SqlQueryRaw<DashboardCountProjection>(sql.ToString())
            .SingleAsync(cancellationToken);
    }

    private async Task<DashboardLowStockDto> GetLowStockAsync(CancellationToken cancellationToken)
    {
        var stockLevelQuery = context.StockLevels
            .AsNoTracking()
            .Where(sl =>
                sl.Product != null
                && sl.Product.IsActive
                && sl.Warehouse != null
                && sl.Warehouse.IsActive
                && sl.Product.MinStockLevel > 0 && sl.Quantity < sl.Product.MinStockLevel); // StockThreshold (FON-12)
        var productsWithoutLevelQuery = context.Products
            .AsNoTracking()
            .Where(p =>
                p.IsActive
                && p.MinStockLevel > 0 && p.StockQuantity < p.MinStockLevel
                && !context.StockLevels.Any(sl =>
                    sl.ProductId == p.Id
                    && sl.Warehouse != null
                    && sl.Warehouse.IsActive));

        var stockLevelRows = stockLevelQuery
            .Select(sl => new
            {
                sl.ProductId,
                ProductCode = sl.Product!.Code,
                ProductName = sl.Product.Name,
                CategoryName = sl.Product.Category != null ? sl.Product.Category.Name : null,
                WarehouseId = (int?)sl.WarehouseId,
                CurrentStock = sl.Quantity,
                sl.Product.MinStockLevel,
                Deficit = sl.Product.MinStockLevel - sl.Quantity
            });

        var missingLevelRows = productsWithoutLevelQuery
            .Select(p => new
            {
                ProductId = p.Id,
                ProductCode = p.Code,
                ProductName = p.Name,
                CategoryName = p.Category != null ? p.Category.Name : null,
                WarehouseId = context.Warehouses
                    .Where(w => w.IsActive)
                    .OrderBy(w => w.Id)
                    .Select(w => (int?)w.Id)
                    .FirstOrDefault(),
                CurrentStock = p.StockQuantity,
                p.MinStockLevel,
                Deficit = p.MinStockLevel - p.StockQuantity
            });

        var lowStockRows = stockLevelRows.Concat(missingLevelRows);
        var totalCount = await lowStockRows.CountAsync(cancellationToken);
        var rows = await lowStockRows
            .OrderByDescending(row => row.Deficit)
            .ThenBy(row => row.ProductId)
            .Take(LowStockTake)
            .ToListAsync(cancellationToken);
        var items = rows
            .Select(row => new DashboardLowStockItemDto
            {
                ProductId = row.ProductId,
                ProductCode = row.ProductCode.Value,
                ProductName = row.ProductName,
                CategoryName = row.CategoryName,
                WarehouseId = row.WarehouseId,
                CurrentStock = row.CurrentStock,
                MinStockLevel = row.MinStockLevel
            })
            .ToList();

        return new DashboardLowStockDto
        {
            TotalCount = totalCount,
            Items = items
        };
    }

    private Task<List<DashboardStockMovementDto>> GetRecentMovementsAsync(
        CancellationToken cancellationToken)
    {
        return context.StockMovements
            .AsNoTracking()
            .OrderByDescending(m => m.Date)
            .ThenByDescending(m => m.Id)
            .Take(RecentMovementTake)
            .Select(m => new DashboardStockMovementDto
            {
                Id = m.Id,
                ProductName = m.Product != null ? m.Product.Name : null,
                WarehouseName = m.Warehouse != null ? m.Warehouse.Name : null,
                MovementType = m.MovementType,
                Quantity = m.Quantity,
                Date = m.Date
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<DashboardWarehouseMovementDto>> GetWarehouseMovementsAsync(
        CancellationToken cancellationToken)
    {
        var recentMovementIds = context.StockMovements
            .AsNoTracking()
            .OrderByDescending(movement => movement.Date)
            .ThenByDescending(movement => movement.Id)
            .Take(ChartMovementTake)
            .Select(movement => movement.Id);
        var sourceRows = context.StockMovements
            .AsNoTracking()
            .Where(m => recentMovementIds.Contains(m.Id) && m.Warehouse != null)
            .Select(m => new
            {
                m.WarehouseId,
                WarehouseName = m.Warehouse!.Name,
                Inbound = m.MovementType == MovementType.In
                    || m.MovementType == MovementType.Return
                    || m.MovementType == MovementType.ReleaseReservation
                        ? m.Quantity
                        : m.MovementType == MovementType.Adjustment && m.QuantityDelta > 0
                            ? m.QuantityDelta.Value
                            : 0,
                Outbound = m.MovementType == MovementType.Out
                    || m.MovementType == MovementType.Sale
                    || m.MovementType == MovementType.Reserve
                    || m.MovementType == MovementType.Transfer
                        ? m.Quantity
                        : m.MovementType == MovementType.Adjustment && m.QuantityDelta < 0
                            ? -m.QuantityDelta.Value
                            : 0
            });

        var transferTargetRows = context.StockMovements
            .AsNoTracking()
            .Where(m =>
                recentMovementIds.Contains(m.Id)
                && m.MovementType == MovementType.Transfer
                && m.DestinationWarehouseId != null
                && m.DestinationWarehouse != null)
            .Select(m => new
            {
                WarehouseId = m.DestinationWarehouseId!.Value,
                WarehouseName = m.DestinationWarehouse!.Name,
                Inbound = m.Quantity,
                Outbound = 0m
            });

        return await sourceRows
            .Concat(transferTargetRows)
            .GroupBy(row => new { row.WarehouseId, row.WarehouseName })
            .Select(group => new DashboardWarehouseMovementDto
            {
                WarehouseId = group.Key.WarehouseId,
                WarehouseName = group.Key.WarehouseName,
                Inbound = group.Sum(row => row.Inbound),
                Outbound = group.Sum(row => row.Outbound)
            })
            .OrderByDescending(row => row.Inbound + row.Outbound)
            .ThenBy(row => row.WarehouseName)
            .Take(ChartWarehouseTake)
            .ToListAsync(cancellationToken);
    }

    private sealed class DashboardCountProjection
    {
        public int? ProductCount { get; set; }
        public int? WarehouseCount { get; set; }
        public int? CategoryCount { get; set; }
    }
}
