using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IStockLevelRepository
{
    Task<StockLevel?> GetByProductAndWarehouseAsync(int productId, int warehouseId);
    Task<IEnumerable<StockLevel>> GetByProductIdAsync(int productId);
    Task<IEnumerable<StockLevel>> GetByWarehouseIdAsync(int warehouseId);

    // Report methods return entities - DTO mapping happens in Application/Controller layer
    Task<IEnumerable<StockLevel>> GetAllStockLevelsWithDetailsAsync();
    Task<IEnumerable<StockLevel>> GetLowStockLevelsAsync();

    // Paginated versions for better performance with large datasets
    Task<(IEnumerable<StockLevel> Items, int TotalCount)> GetAllStockLevelsWithDetailsPagedAsync(int pageNumber, int pageSize);
    Task<(IEnumerable<StockLevel> Items, int TotalCount)> GetLowStockLevelsPagedAsync(int pageNumber, int pageSize);

    Task<StockLevel> AddOrUpdateAsync(StockLevel stockLevel);
    Task UpdateQuantityAsync(int productId, int warehouseId, decimal quantity);
}

