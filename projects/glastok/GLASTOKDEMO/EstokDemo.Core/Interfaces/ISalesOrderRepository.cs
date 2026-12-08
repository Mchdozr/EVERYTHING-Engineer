using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface ISalesOrderRepository
{
    Task<SalesOrder?> GetByIdAsync(int id);
    Task<SalesOrder?> GetByIdWithItemsAsync(int id);
    Task<SalesOrder?> GetByIdWithItemsAsync(int id, CancellationToken cancellationToken);
    Task<SalesOrder?> GetByIdWithItemsForUpdateAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Siparişteki ürünlerin Id'leri (stok kilidi için, sipariş yüklenmeden önce).</summary>
    Task<IReadOnlyList<int>> GetItemProductIdsAsync(int orderId, CancellationToken cancellationToken = default);
    /// <summary>FON-14: depoda bu ürünü rezerve etmiş onaylı siparişlerin numaraları.</summary>
    Task<IReadOnlyList<string>> GetConfirmedOrderNumbersReservingAsync(
        int productId,
        int warehouseId,
        CancellationToken cancellationToken = default);
    Task<(IEnumerable<SalesOrder> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, OrderStatus? status = null, int? customerId = null);
    Task<(IEnumerable<SalesOrder> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        OrderStatus? status,
        int? customerId,
        CancellationToken cancellationToken);
    Task<SalesOrder> AddAsync(SalesOrder order);
    Task UpdateAsync(SalesOrder order);
    Task<string> GenerateOrderNumberAsync();
    Task<bool> ExistsAsync(int id);

    /// <summary>
    /// Taslak sipariş kalemlerinin ürün+depo bazında toplamı (onay bekleyen, rezerve edilmemiş talep).
    /// </summary>
    Task<IReadOnlyDictionary<int, decimal>> GetPendingDraftQuantitiesByWarehouseForProductAsync(int productId, int? excludeSalesOrderId = null);
}
