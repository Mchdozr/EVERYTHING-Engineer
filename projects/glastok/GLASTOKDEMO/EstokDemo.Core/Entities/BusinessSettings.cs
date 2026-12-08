using System.Globalization;

namespace EstokDemo.Core.Entities;

/// <summary>
/// ÜRN-04: işletme ayarları (tek satır, Id = 1). Önceden kodda sabitti: belge numarası
/// FTR-yyyy-00001 / SIP-yyyy-00001, KDV %0/%1/%10/%20, para birimi ₺, saat dilimi UTC+3.
/// </summary>
public class BusinessSettings
{
    public const int SingletonId = 1;
    public const int MaxDocumentNumberLength = 20;

    public int Id { get; set; } = SingletonId;

    // Belge numarası: ÖNEK-YIL-00001 (yıl isteğe bağlı) ve sıra hanesi.
    public string InvoicePrefix { get; set; } = "FTR";
    public string OrderPrefix { get; set; } = "SIP";
    public bool NumberIncludesYear { get; set; } = true;
    public int NumberDigits { get; set; } = 5;

    /// <summary>Geçerli KDV oranları, ';' ile ayrılmış (nokta ondalık): "0;1;10;20".</summary>
    public string VatRates { get; set; } = "0;1;10;20";
    public decimal DefaultVatRate { get; set; } = 20;

    // Para birimi yalnızca gösterim içindir (kur çevrimi yok; tüm tutarlar tek para biriminde).
    public string CurrencyCode { get; set; } = "TRY";
    public string CurrencySymbol { get; set; } = "₺";

    /// <summary>İşletme saat dilimi: UTC farkı (dakika). Türkiye +180 (yaz saati yok).</summary>
    public int UtcOffsetMinutes { get; set; } = 180;

    public DateTime? UpdatedAt { get; set; }

    public IReadOnlyList<decimal> ParseVatRates() =>
        VatRates.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => decimal.Parse(part, NumberStyles.Number, CultureInfo.InvariantCulture))
            .Distinct()
            .Order()
            .ToList();

    public static string FormatVatRates(IEnumerable<decimal> rates) =>
        string.Join(';', rates.Distinct().Order().Select(rate => rate.ToString("0.##", CultureInfo.InvariantCulture)));

    /// <summary>"FTR-2026-" veya yılsız "FTR-".</summary>
    public string NumberPrefix(string prefix, int year) => NumberIncludesYear ? $"{prefix}-{year}-" : $"{prefix}-";

    public string FormatNumber(string prefix, int year, int sequence) =>
        NumberPrefix(prefix, year) + sequence.ToString("D" + NumberDigits, CultureInfo.InvariantCulture);
}
