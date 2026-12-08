namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// Domain event handler interface
/// Her domain event tipi için bir veya daha fazla handler implement edilebilir
/// Handler'lar side effect'leri yönetir (logging, notification, cache invalidation vb.)
/// </summary>
/// <typeparam name="TEvent">İşlenecek event tipi</typeparam>
public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    /// <summary>
    /// Domain event'i işler
    /// </summary>
    /// <param name="domainEvent">İşlenecek event</param>
    /// <param name="cancellationToken">İptal token'ı</param>
    /// <returns>Asenkron işlem</returns>
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default);
}
