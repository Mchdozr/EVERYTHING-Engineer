namespace EstokDemo.Blazor.Services;

/// <summary>
/// Kapsam dışı / henüz canlıya alınmamış modüllerin arayüzde görünürlüğü.
/// appsettings: <c>"Features": { "EInvoice": false }</c>, env: <c>Features__EInvoice=true</c>.
/// </summary>
public sealed class FeatureFlags
{
    public const string SectionName = "Features";

    /// <summary>
    /// e-Fatura menüsü, geçmiş sayfası, gönder butonu, entegratör ayarı ve izinleri (ÜRN-08).
    /// Modül teslim kapsamı dışında olduğu için varsayılan kapalı.
    /// </summary>
    public bool EInvoice { get; set; }
}
