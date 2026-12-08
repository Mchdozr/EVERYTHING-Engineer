using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IStockMovementRepository
{
    Task<StockMovement?> GetByIdAsync(int id);
    Task<IEnumerable<StockMovement>> GetAllAsync();
    Task<IEnumerable<StockMovement>> GetByProductIdAsync(int productId);
    Task<IEnumerable<StockMovement>> GetByWarehouseIdAsync(int warehouseId);
    Task<IEnumerable<StockMovement>> GetByDateRangeAsync(DateTime startDate, DateTime endDate);
    Task<StockMovement> AddAsync(StockMovement stockMovement);
    Task UpdateAsync(StockMovement stockMovement);
    Task<bool> ExistsAsync(int id);

    // ==================== SPECIFICATION PATTERN METHODS ====================
    // Specification pattern ile esnek sorgulama - query logic repository'den ayrıştırılır

    /// <summary>
    /// Specification'a uyan TEK stok hareketi döner
    /// Bulamazsa null döner
    /// </summary>
    Task<StockMovement?> FindOneAsync(ISpecification<StockMovement> spec);

    /// <summary>
    /// Specification'a uyan TÜM stok hareketlerini döner
    /// Kullanım: FindAsync(new StockMovementsByProductSpecification(productId))
    /// </summary>
    Task<IEnumerable<StockMovement>> FindAsync(ISpecification<StockMovement> spec);

    /// <summary>
    /// Specification'a uyan stok hareketi sayısını döner
    /// Sayfalama için toplam kayıt sayısını bulmak için kullanılır
    /// </summary>
    Task<int> CountAsync(ISpecification<StockMovement> spec);

    /// <summary>
    /// Filtrelenmiş ve sayfalanmış stok hareketlerini DB seviyesinde döner.
    /// Tarihe göre azalan sıralanır (en yeni önce).
    /// </summary>
    Task<(IEnumerable<StockMovement> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        int? productId = null,
        int? warehouseId = null,
        MovementType? movementType = null,
        DateTime? startDate = null,
        DateTime? endDate = null);
    Task<(IEnumerable<StockMovement> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        int? productId,
        int? warehouseId,
        MovementType? movementType,
        DateTime? startDate,
        DateTime? endDate,
        CancellationToken cancellationToken);
}

