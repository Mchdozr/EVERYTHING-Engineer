namespace EstokDemo.Core.Interfaces;

/// <summary>
/// Unit of Work pattern - Transaction yönetimi ve domain event dispatch için kullanılır
/// Repository'ler DI ile ayrı ayrı inject edilir
/// </summary>
public interface IUnitOfWork : IDisposable
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
    void ClearChangeTracker();

    /// <summary>
    /// İyimser kilit (FON-15): kaydın sürüm alanının (eşzamanlılık belirteci), formu açan kullanıcının
    /// gördüğü değerde olmasını bekle. Arada başkası kaydettiyse SaveChanges
    /// <c>DbUpdateConcurrencyException</c> fırlatır (API'de 409).
    /// </summary>
    void ExpectOriginalValue(object entity, string concurrencyTokenProperty, object value);
}

