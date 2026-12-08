using EstokDemo.Core.Domain.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Events;

/// <summary>
/// Domain event dispatcher implementation
/// Implements Core's IDomainEventDispatcher interface
/// </summary>
public class DomainEventDispatcher : Core.Domain.Events.IDomainEventDispatcher
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DomainEventDispatcher>? _logger;

    public DomainEventDispatcher(IServiceProvider serviceProvider, ILogger<DomainEventDispatcher>? logger = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
        var handlers = _serviceProvider.GetServices(handlerType);

        foreach (var handler in handlers)
        {
            var method = handlerType.GetMethod("HandleAsync");
            if (method != null)
            {
                Task? task = null;
                try
                {
                    task = (Task?)method.Invoke(handler, new object[] { domainEvent, cancellationToken });
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex,
                        "Domain event handler invoke failed. EventType: {EventType}, HandlerType: {HandlerType}",
                        domainEvent.GetType().Name, handler?.GetType().Name);
                    continue;
                }

                if (task == null)
                    continue;

                try
                {
                    await task;
                }
                catch (ObjectDisposedException ex)
                {
                    // ASYNC-FIX: Surface as warning instead of silent swallow upstream.
                    // Indicates a handler ran past the request scope's lifetime — a
                    // real correctness problem (lost notifications) that needs alerting,
                    // not a benign log line.
                    _logger?.LogWarning(ex,
                        "Domain event handler ran after scope disposal — notification likely lost. EventType: {EventType}, HandlerType: {HandlerType}",
                        domainEvent.GetType().Name, handler?.GetType().Name);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Caller cancelled — propagate so UnitOfWork can record dropped events.
                    throw;
                }
                catch (Exception ex)
                {
                    // One handler failing should not skip the rest.
                    _logger?.LogError(ex,
                        "Domain event handler threw. EventType: {EventType}, HandlerType: {HandlerType}",
                        domainEvent.GetType().Name, handler?.GetType().Name);
                }
            }
        }
    }

    public async Task DispatchManyAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        foreach (var domainEvent in domainEvents)
        {
            await DispatchAsync(domainEvent, cancellationToken);
        }
    }
}

