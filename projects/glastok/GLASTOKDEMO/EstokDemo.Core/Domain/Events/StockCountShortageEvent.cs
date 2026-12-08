using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// FON-14: fiziksel sayım, depodaki rezerve miktarın altında çıktı. Sayım kaydedildi; onaylı
/// siparişlerin rezervasyonları korunuyor ama depoda karşılığı yok (eksik = rezerve - sayılan).
/// </summary>
public record StockCountShortageEvent(
    Product Product,
    int WarehouseId,
    decimal CountedQuantity,
    decimal ReservedQuantity
) : IDomainEvent
{
    public decimal Shortage => ReservedQuantity - CountedQuantity;

    public DateTime OccurredOn { get; } = DateTime.UtcNow;
}
