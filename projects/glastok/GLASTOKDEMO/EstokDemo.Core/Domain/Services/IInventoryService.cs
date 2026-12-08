using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Services;

/// <summary>
/// Stok yönetimi için domain service interface
/// </summary>
public interface IInventoryService
{
    Task ProcessStockMovementAsync(StockMovement movement, CancellationToken cancellationToken = default);

    Task<StockMovementResult> ReceiveStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default);
    Task<StockMovementResult> IssueStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default);
    Task<StockMovementResult> TransferStockAsync(int productId, int sourceWarehouseId, int destinationWarehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default);
    Task<StockMovementResult> AdjustStockAsync(int productId, int warehouseId, decimal actualQuantity, int? userId, string? notes, CancellationToken cancellationToken = default);
    Task<StockMovementResult> ReturnStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default);
}

