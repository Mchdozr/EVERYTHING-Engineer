using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// Ürün fiyatı değiştiğinde yayınlanan domain event
/// </summary>
public record ProductPriceChangedEvent(
    Product Product,
    Money OldPrice,
    Money NewPrice,
    string Reason
) : IDomainEvent
{
    public DateTime OccurredOn { get; } = DateTime.UtcNow;
}

