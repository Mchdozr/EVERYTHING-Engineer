using System.Globalization;

namespace EstokDemo.Core;

/// <summary>
/// FON-18: ondalık miktarlar için ortak kurallar. Veritabanında decimal(18,3) tutulur; ekranda
/// sondaki sıfırlar gösterilmez (5,000 → 5; 2,500 → 2,5).
/// </summary>
public static class Quantities
{
    public const int MaxDecimals = 3;

    public static bool HasAtMostDecimals(decimal value, int decimals) =>
        decimal.Round(value, Math.Clamp(decimals, 0, MaxDecimals)) == value;

    public static string Format(decimal value, IFormatProvider? provider = null) =>
        value.ToString("0.###", provider ?? CultureInfo.CurrentCulture);

    /// <summary>"2,5 m", "12 adet".</summary>
    public static string Format(decimal value, string? unitSymbol, IFormatProvider? provider = null) =>
        string.IsNullOrWhiteSpace(unitSymbol) ? Format(value, provider) : $"{Format(value, provider)} {unitSymbol}";

    /// <summary>
    /// Sondaki sıfırları atar (veritabanından gelen 20.00 → 20). Seçim kutusu bağlamalarında değer
    /// "20.00" yazılıp "20" seçeneğiyle eşleşmiyordu.
    /// </summary>
    public static decimal Normalize(decimal value) => value / 1.000000000000000000000000000000000m;

    /// <summary>Ekran kısayolu: veritabanından gelen 58819.000 → "58819".</summary>
    public static string Qty(this decimal value) => Format(value);

    public static string Qty(this decimal value, string? unitSymbol) => Format(value, unitSymbol);

    /// <summary>Sayı alanının step değeri: 0 → "1", 2 → "0.01".</summary>
    public static string Step(int decimals) =>
        decimals <= 0 ? "1" : "0." + new string('0', Math.Min(decimals, MaxDecimals) - 1) + "1";
}
