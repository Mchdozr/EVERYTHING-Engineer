using System.Globalization;

namespace EstokDemo.Application.Validators;

/// <summary>
/// Geçerli KDV oranları (FON-05). Varsayılan Türkiye: %0, %1, %10, %20. ÜRN-04: oranlar işletme
/// ayarlarından yüklenir (mevzuat değişince kod değişmeden güncellenir); arayüz de yalnızca bunları sunar.
/// </summary>
public static class VatRates
{
    public static readonly IReadOnlyList<decimal> TurkeyDefaults = [0m, 1m, 10m, 20m];

    private static volatile Snapshot _current = new([.. TurkeyDefaults], 20m);

    public static IReadOnlyList<decimal> Allowed => _current.Rates;

    /// <summary>Yeni satırlarda önerilen oran.</summary>
    public static decimal Default => _current.DefaultRate;

    public static string Message
    {
        get
        {
            var labels = Allowed.Select(rate => "%" + rate.ToString("0.##", CultureInfo.InvariantCulture)).ToList();
            var text = labels.Count == 1 ? labels[0] : $"{string.Join(", ", labels.Take(labels.Count - 1))} veya {labels[^1]}";
            return $"KDV oranı {text} olmalıdır.";
        }
    }

    public static bool IsAllowed(decimal rate) => _current.Rates.Contains(rate);

    public static void Configure(IEnumerable<decimal> rates, decimal defaultRate)
    {
        var list = rates.Distinct().Order().ToArray();
        if (list.Length == 0)
            list = [.. TurkeyDefaults];
        _current = new Snapshot(list, list.Contains(defaultRate) ? defaultRate : list[^1]);
    }

    private sealed record Snapshot(decimal[] Rates, decimal DefaultRate);
}
