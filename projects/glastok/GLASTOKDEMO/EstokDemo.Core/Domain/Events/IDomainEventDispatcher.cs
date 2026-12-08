namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// Domain event dispatcher interface
/// Event'leri ilgili handler'lara yönlendirir
/// UnitOfWork tarafından SaveChangesAsync sonrası çağrılır
/// </summary>
public interface IDomainEventDispatcher
{
    /// <summary>
    /// Tek bir domain event'i dispatch eder
    /// </summary>
    /// <param name="domainEvent">Dispatch edilecek event</param>
    /// <param name="cancellationToken">İptal token'ı</param>
    /// <returns>Asenkron işlem</returns>
    Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Birden fazla domain event'i batch olarak dispatch eder
    /// </summary>
    /// <param name="domainEvents">Dispatch edilecek event'ler</param>
    /// <param name="cancellationToken">İptal token'ı</param>
    /// <returns>Asenkron işlem</returns>
    Task DispatchManyAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default);
}
