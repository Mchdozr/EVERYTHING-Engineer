using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// Stok seviyesi değiştiğinde yayınlanan domain event
/// </summary>
public record StockLevelChangedEvent(
    Product Product,
    int WarehouseId,
    decimal OldQuantity,
    decimal NewQuantity,
    MovementType MovementType,
    string? Notes
) : IDomainEvent
{
    public DateTime OccurredOn { get; } = DateTime.UtcNow;
}

