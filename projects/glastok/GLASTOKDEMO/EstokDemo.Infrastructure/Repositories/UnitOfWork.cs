using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;
    private readonly Core.Domain.Events.IDomainEventDispatcher _eventDispatcher;
    private readonly ILogger<UnitOfWork> _logger;
    private IDbContextTransaction? _transaction;
    // Events captured during SaveChanges inside an open transaction. Dispatched after CommitTransactionAsync
    // so handler side-effects (e.g. NotificationRepository.AddAsync) are not silently rolled back when the
    // outer flow rolls back; conversely, handler failures cannot taint a successful business commit.
    private readonly List<Core.Domain.Events.IDomainEvent> _pendingEvents = new();

    public UnitOfWork(
        ApplicationDbContext context,
        Core.Domain.Events.IDomainEventDispatcher eventDispatcher,
        ILogger<UnitOfWork> logger)
    {
        _context = context;
        _eventDispatcher = eventDispatcher;
        _logger = logger;
    }

    // Repository'ler artık DI ile inject ediliyor, UnitOfWork sadece transaction yönetimi için kullanılıyor

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // ==================== DOMAIN EVENTS AUTO-DISPATCH ====================
        // 1. Veritabanına değişiklikleri kaydet
        var result = await _context.SaveChangesAsync(cancellationToken);

        // 2. Tüm Product aggregate root'larından domain event'leri topla
        var domainEvents = _context.ChangeTracker
            .Entries<Product>()
            .Where(e => e.Entity.DomainEvents.Any())
            .SelectMany(e => e.Entity.DomainEvents)
            .ToList();

        // 3. Event'leri entity'lerden temizle (tekrar dispatch edilmesin)
        foreach (var entry in _context.ChangeTracker.Entries<Product>())
        {
            entry.Entity.ClearDomainEvents();
        }

        // 4. Event dispatch stratejisi:
        //   - Transaction açıkken: handler'lar (NotificationRepository.AddAsync vb.) outer
        //     tx'in atomicity unit'ine dahil olur. Bir outer rollback notification'ları da
        //     siliyordu; handler exception'ı da silently swallow edilip tx commit ediliyordu.
        //     Cozum: event'leri buffer'a al, outer CommitTransactionAsync sonrasi dispatch et.
        //     Boylece handler hatasi commit'i KIRMAZ ama outer rollback handler tarafindan
        //     yazilan satirlari yanlislikla kaybetmez (handler hic calismaz).
        //   - Transaction yokken: eski davranisi koru — SaveChanges zaten kalici, hemen dispatch.
        if (_transaction != null)
        {
            _pendingEvents.AddRange(domainEvents);
        }
        else
        {
            await DispatchEventsAsync(domainEvents, cancellationToken);
        }

        return result;
    }

    private async Task DispatchEventsAsync(IEnumerable<Core.Domain.Events.IDomainEvent> events, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in events)
        {
            try
            {
                await _eventDispatcher.DispatchAsync(domainEvent, cancellationToken);
            }
            catch (Exception ex)
            {
                // Outer transaction zaten commit edildi (veya hic yoktu) — event handler hatasi
                // basarili business commit'i geri alamaz. Hatayi logluyoruz; ileride outbox
                // pattern'e gecirilebilir.
                _logger.LogError(ex,
                    "Domain event dispatch hatasi. EventType: {EventType}",
                    domainEvent.GetType().Name);
            }
        }
    }

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        _transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction != null)
        {
            await _transaction.CommitAsync(cancellationToken);
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        // Outer commit basarili — buffered domain event'leri simdi dispatch et.
        if (_pendingEvents.Count > 0)
        {
            var events = _pendingEvents.ToList();
            _pendingEvents.Clear();
            await DispatchEventsAsync(events, cancellationToken);
        }
    }

    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction != null)
        {
            await _transaction.RollbackAsync(cancellationToken);
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        // Rollback olduguna gore buffered event'leri dispatch ETME — handler'lar commit
        // edilmemis state'e dayali yan etki uretmesin (ornek: stok aslinda dusmedi ama
        // dusurulmus gibi notification gitmesin).
        _pendingEvents.Clear();
    }

    public void ClearChangeTracker()
    {
        _context.ChangeTracker.Clear();
    }

    public void ExpectOriginalValue(object entity, string concurrencyTokenProperty, object value)
    {
        // UPDATE ... WHERE <belirteç> = @original: kayıt, istemcinin okuduğu sürümden sonra
        // değiştiyse etkilenen satır 0 olur ve EF eşzamanlılık hatası verir.
        var property = _context.Entry(entity).Property(concurrencyTokenProperty);
        if (!property.Metadata.IsConcurrencyToken)
            throw new InvalidOperationException($"{concurrencyTokenProperty} bir eşzamanlılık belirteci değil.");
        property.OriginalValue = value;
    }

    public void Dispose()
    {
        _transaction?.Dispose();
    }
}

