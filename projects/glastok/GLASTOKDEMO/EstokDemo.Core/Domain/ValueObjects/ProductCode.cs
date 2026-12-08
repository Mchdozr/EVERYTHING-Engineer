namespace EstokDemo.Core.Domain.ValueObjects;

/// <summary>
/// Ürün kodu Value Object - Immutable ve validasyonlu
/// </summary>
public record ProductCode
{
    public string Value { get; }

    private ProductCode(string value)
    {
        Value = value;
    }

    public static ProductCode Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Ürün kodu boş olamaz.", nameof(value));

        // Bas/son bosluklari kirp — " SKU001" ile "SKU001" sessiz dictionary mismatch'i onlenir.
        var trimmed = value.Trim();

        if (trimmed.Length > 50)
            throw new ArgumentException("Ürün kodu en fazla 50 karakter olabilir.", nameof(value));

        return new ProductCode(trimmed);
    }

    public static implicit operator string(ProductCode code) => code.Value;
    public static implicit operator ProductCode(string value) => Create(value);

    public override string ToString() => Value;
}

