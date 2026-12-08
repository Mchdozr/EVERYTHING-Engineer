using EstokDemo.Core.Domain.Events;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Events;

/// <summary>
/// Product price changed event handler
/// </summary>
public class ProductPriceChangedEventHandler : Core.Domain.Events.IDomainEventHandler<ProductPriceChangedEvent>
{
    private readonly ILogger<ProductPriceChangedEventHandler> _logger;

    public ProductPriceChangedEventHandler(ILogger<ProductPriceChangedEventHandler> logger)
    {
        _logger = logger;
    }

    public Task HandleAsync(ProductPriceChangedEvent domainEvent, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "Ürün fiyatı değişti - Ürün: {ProductId}, Eski: {OldPrice}, Yeni: {NewPrice}, Neden: {Reason}",
            domainEvent.Product.Id,
            domainEvent.OldPrice.Amount,
            domainEvent.NewPrice.Amount,
            domainEvent.Reason);

        return Task.CompletedTask;
    }
}

