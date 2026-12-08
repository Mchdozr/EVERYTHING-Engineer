namespace EstokDemo.Core;

/// <summary>
/// ÜRN-04: para birimi gösterimi (işletme ayarlarından; varsayılan ₺ / TRY). Her müşteri ayrı kurulum
/// olduğundan süreç geneli tek değer yeterlidir; tutarlar çevrilmez.
/// </summary>
public static class CurrencyDisplay
{
    private static volatile string _symbol = "₺";
    private static volatile string _code = "TRY";

    public static string Symbol => _symbol;
    public static string Code => _code;

    public static void Configure(string code, string symbol)
    {
        _code = string.IsNullOrWhiteSpace(code) ? "TRY" : code.Trim();
        _symbol = string.IsNullOrWhiteSpace(symbol) ? "₺" : symbol.Trim();
    }
}
