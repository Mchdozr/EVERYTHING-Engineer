namespace EstokDemo.Core.Domain.ValueObjects;

/// <summary>
/// Barkod türleri
/// </summary>
public enum BarcodeType
{
    EAN13,      // 13 haneli European Article Number
    EAN8,       // 8 haneli European Article Number
    UPCA,       // 12 haneli Universal Product Code
    Code128,    // Alfanumerik barkod
    Other       // Diğer formatlar
}

/// <summary>
/// Barkod Value Object - Immutable ve format kontrolü
/// </summary>
public record Barcode
{
    public string Value { get; }
    public BarcodeType Type { get; }

    private Barcode(string value, BarcodeType type)
    {
        Value = value;
        Type = type;
    }

    public static Barcode Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Barkod boş olamaz.", nameof(value));

        // Trim spaces
        value = value.Trim();

        if (value.Length > 100)
            throw new ArgumentException("Barkod en fazla 100 karakter olabilir.", nameof(value));

        var type = DetectBarcodeType(value);
        return new Barcode(value, type);
    }

    private static BarcodeType DetectBarcodeType(string value)
    {
        // Check if all characters are digits
        bool isAllDigits = value.All(char.IsDigit);

        if (isAllDigits)
        {
            return value.Length switch
            {
                13 => BarcodeType.EAN13,
                8 => BarcodeType.EAN8,
                12 => BarcodeType.UPCA,
                _ => BarcodeType.Other
            };
        }

        // Alphanumeric - likely Code128
        if (value.Any(char.IsLetterOrDigit))
        {
            return BarcodeType.Code128;
        }

        return BarcodeType.Other;
    }

    public static implicit operator string(Barcode barcode) => barcode.Value;
    public static implicit operator Barcode(string value) => Create(value);

    public override string ToString() => $"{Value} ({Type})";
}
