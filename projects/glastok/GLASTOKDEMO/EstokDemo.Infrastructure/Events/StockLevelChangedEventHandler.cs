using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Entities;
using Microsoft.Extensions.Logging;
using EstokDemo.Core;

namespace EstokDemo.Infrastructure.Events;

/// <summary>
/// Stock level changed event handler - creates notifications for critical stock events
/// </summary>
public class StockLevelChangedEventHandler : Core.Domain.Events.IDomainEventHandler<StockLevelChangedEvent>
{
    private readonly ILogger<StockLevelChangedEventHandler> _logger;
    private readonly INotificationService _notificationService;

    public StockLevelChangedEventHandler(
        ILogger<StockLevelChangedEventHandler> logger,
        INotificationService notificationService)
    {
        _logger = logger;
        _notificationService = notificationService;
    }

    public async Task HandleAsync(StockLevelChangedEvent domainEvent, CancellationToken cancellationToken = default)
    {
        var product = domainEvent.Product;

        _logger.LogInformation(
            "Stok seviyesi degisti - Urun: {ProductId}, Depo: {WarehouseId}, Eski: {OldQuantity}, Yeni: {NewQuantity}, Tip: {MovementType}",
            product.Id,
            domainEvent.WarehouseId,
            domainEvent.OldQuantity,
            domainEvent.NewQuantity,
            domainEvent.MovementType);

        // Out / Reserve / Sale — satilabilir veya fiziksel stok dustugunde alarm.
        // Reserve: Quantity degismez; sadece AvailableQuantity duser — IsStockCritical() tetiklenmezdi (bug fix).
        if (domainEvent.MovementType == MovementType.Out
            || domainEvent.MovementType == MovementType.Sale
            || domainEvent.MovementType == MovementType.Reserve)
        {
            // Eşik geçişi: önceden düşük değilken şimdi düşük (tanım: StockThreshold, FON-12).
            var crossedLowThreshold = domainEvent.MovementType switch
            {
                MovementType.Reserve => !StockThreshold.IsLow(domainEvent.OldQuantity, product.MinStockLevel)
                    && StockThreshold.IsLow(domainEvent.NewQuantity, product.MinStockLevel),
                _ => false
            };

            // Out/Sale: Product.StockQuantity handler aninda zaten guncel (dusmus); eski toplam geri yukle.
            var delta = domainEvent.OldQuantity - domainEvent.NewQuantity;
            var oldTotalStock = domainEvent.MovementType is MovementType.Out or MovementType.Sale
                ? product.StockQuantity + delta
                : product.StockQuantity;

            var crossedPhysicalMinimum = domainEvent.MovementType is MovementType.Out or MovementType.Sale
                && !StockThreshold.IsLow(oldTotalStock, product.MinStockLevel)
                && product.IsStockCritical();

            if (crossedLowThreshold || crossedPhysicalMinimum)
            {
                var reportedQty = domainEvent.MovementType == MovementType.Reserve
                    ? domainEvent.NewQuantity
                    : product.StockQuantity;

                _logger.LogWarning(
                    "Dusuk stok uyarisi olusturuluyor - Urun: {ProductName}, Stok: {Stock}, Min: {MinStock}, Tip: {Type}",
                    product.Name, reportedQty, product.MinStockLevel, domainEvent.MovementType);

                await _notificationService.CreateLowStockAlertAsync(
                    product.Id,
                    product.Name,
                    reportedQty,
                    product.MinStockLevel);
            }
        }

        // In / Return / ReleaseReservation efektif olarak stok yukselir.
        if (domainEvent.MovementType == MovementType.In
            || domainEvent.MovementType == MovementType.Return
            || domainEvent.MovementType == MovementType.ReleaseReservation)
        {
            bool wasCritical = StockThreshold.IsLow(domainEvent.OldQuantity, product.MinStockLevel);
            bool isNowNormal = !product.IsStockCritical();

            if (wasCritical && isNowNormal)
            {
                _logger.LogInformation(
                    "Stok yenilendi bildirimi olusturuluyor - Urun: {ProductName}, Yeni Stok: {Stock}",
                    product.Name, product.StockQuantity);

                await _notificationService.CreateStockRestoredNotificationAsync(
                    product.Id,
                    product.Name,
                    product.StockQuantity);
            }
        }
    }
}

