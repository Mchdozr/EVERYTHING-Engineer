namespace EstokDemo.Core.Domain.Events;

/// <summary>
/// Domain Event interface - Tüm domain event'ler bu interface'i implement eder
/// </summary>
public interface IDomainEvent
{
    DateTime OccurredOn { get; }
}

