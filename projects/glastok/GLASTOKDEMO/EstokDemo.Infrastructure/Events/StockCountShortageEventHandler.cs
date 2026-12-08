using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Events;

/// <summary>
/// FON-14: sayım rezerve miktarın altında çıktığında etkilenen onaylı siparişleri bildirir.
/// Sayım kaydedilmiştir; bu siparişler faturalanırken stok yetmeyecek.
/// </summary>
public class StockCountShortageEventHandler : IDomainEventHandler<StockCountShortageEvent>
{
    private const int MaxListedOrders = 20;

    private readonly ISalesOrderRepository _orderRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly INotificationService _notificationService;
    private readonly ILogger<StockCountShortageEventHandler> _logger;

    public StockCountShortageEventHandler(
        ISalesOrderRepository orderRepository,
        IWarehouseRepository warehouseRepository,
        INotificationService notificationService,
        ILogger<StockCountShortageEventHandler> logger)
    {
        _orderRepository = orderRepository;
        _warehouseRepository = warehouseRepository;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task HandleAsync(StockCountShortageEvent domainEvent, CancellationToken cancellationToken = default)
    {
        var product = domainEvent.Product;
        var orderNumbers = await _orderRepository.GetConfirmedOrderNumbersReservingAsync(
            product.Id, domainEvent.WarehouseId, cancellationToken);
        var warehouseName = (await _warehouseRepository.GetByIdAsync(domainEvent.WarehouseId))?.Name
            ?? $"Depo #{domainEvent.WarehouseId}";

        var orders = orderNumbers.Count == 0
            ? "-"
            : string.Join(", ", orderNumbers.Take(MaxListedOrders))
                + (orderNumbers.Count > MaxListedOrders ? $" (+{orderNumbers.Count - MaxListedOrders})" : "");

        _logger.LogWarning(
            "Sayim rezerve miktarin altinda - Urun: {ProductId}, Depo: {WarehouseId}, Sayilan: {Counted}, Rezerve: {Reserved}, Siparisler: {Orders}",
            product.Id, domainEvent.WarehouseId, domainEvent.CountedQuantity, domainEvent.ReservedQuantity, orders);

        await _notificationService.CreateSystemNotificationAsync(
            "Sayım: siparişlere ayrılan stok karşılanamıyor",
            $"{product.Name} ({product.Code.Value}), {warehouseName}: sayılan {domainEvent.CountedQuantity}, " +
            $"siparişlere ayrılmış {domainEvent.ReservedQuantity}, eksik {domainEvent.Shortage}. " +
            $"Etkilenen onaylı siparişler: {orders}. Stok girişi yapın veya siparişleri güncelleyin.");
    }
}
