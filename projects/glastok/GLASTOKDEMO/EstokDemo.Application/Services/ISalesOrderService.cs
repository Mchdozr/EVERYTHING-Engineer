using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface ISalesOrderService
{
    Task<PagedResultDto<SalesOrderDto>> GetOrdersAsync(int pageNumber, int pageSize, int? status = null, int? customerId = null);
    Task<PagedResultDto<SalesOrderDto>> GetOrdersAsync(
        int pageNumber,
        int pageSize,
        int? status,
        int? customerId,
        CancellationToken cancellationToken);
    Task<SalesOrderDto?> GetOrderByIdAsync(int id);
    Task<SalesOrderDto?> GetOrderByIdAsync(int id, CancellationToken cancellationToken);
    Task<SalesOrderDto> CreateOrderAsync(CreateSalesOrderDto dto, int userId);
    Task ConfirmOrderAsync(int id, int confirmedByUserId);
    /// <param name="ownDraftOnlyUserId">
    /// Verilirse yalnızca bu kullanıcının oluşturduğu taslak sipariş iptal edilebilir (Satış rolü, GÜV-05);
    /// aksi halde <see cref="UnauthorizedAccessException"/>.
    /// </param>
    Task CancelOrderAsync(int id, int? ownDraftOnlyUserId = null);
    Task UpdateFulfillmentStatusAsync(int id, int newStatus, int updatedByUserId);
}
