namespace EstokDemo.Core.Domain.ValueObjects;

/// <summary>
/// Para Value Object - Immutable ve validasyonlu
/// </summary>
public record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money CreateTurkishLira(decimal amount)
    {
        if (amount < 0)
            throw new ArgumentException("Para miktarı negatif olamaz.", nameof(amount));

        return new Money(amount, "TRY");
    }

    public static Money operator *(Money money, int multiplier)
    {
        return new Money(money.Amount * multiplier, money.Currency);
    }

    // FON-18: ondalık miktarla çarpım (2,5 m × birim fiyat).
    public static Money operator *(Money money, decimal multiplier)
    {
        return new Money(money.Amount * multiplier, money.Currency);
    }

    public static Money operator +(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(a.Amount + b.Amount, a.Currency);
    }

    public static Money operator -(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(a.Amount - b.Amount, a.Currency);
    }

    private static void EnsureSameCurrency(Money a, Money b)
    {
        // Cross-currency aritmetik DEFAULT'ta sessiz hata yaratir; explicit hatayla
        // bir donusum saglanmadan toplamayi engelle.
        if (!string.Equals(a.Currency, b.Currency, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Farkli para birimleri ({a.Currency} vs {b.Currency}) — once donusum yapin.");
    }

    public static implicit operator decimal(Money money) => money.Amount;
}

