namespace EstokDemo.Core.Domain.ValueObjects;

/// <summary>
/// Value Object base class - Eşitlik karşılaştırması için temel sınıf
/// Value object'ler değişmez (immutable) ve değerlerine göre karşılaştırılır
/// </summary>
public abstract class ValueObject
{
    /// <summary>
    /// Eşitlik kontrolü için kullanılacak bileşenleri döndürür
    /// </summary>
    protected abstract IEnumerable<object?> GetEqualityComponents();

    /// <summary>
    /// İki value object'in eşit olup olmadığını kontrol eder
    /// </summary>
    public override bool Equals(object? obj)
    {
        if (obj == null || obj.GetType() != GetType())
        {
            return false;
        }

        var other = (ValueObject)obj;

        return GetEqualityComponents()
            .SequenceEqual(other.GetEqualityComponents());
    }

    /// <summary>
    /// Hash code hesaplama - eşitlik karşılaştırması için gerekli
    /// </summary>
    public override int GetHashCode()
    {
        return GetEqualityComponents()
            .Select(x => x?.GetHashCode() ?? 0)
            .Aggregate((x, y) => x ^ y);
    }

    /// <summary>
    /// Eşitlik operatörü overload
    /// </summary>
    public static bool operator ==(ValueObject? left, ValueObject? right)
    {
        if (left is null && right is null)
            return true;

        if (left is null || right is null)
            return false;

        return left.Equals(right);
    }

    /// <summary>
    /// Eşitsizlik operatörü overload
    /// </summary>
    public static bool operator !=(ValueObject? left, ValueObject? right)
    {
        return !(left == right);
    }
}
