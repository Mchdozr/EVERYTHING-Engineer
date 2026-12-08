namespace EstokDemo.API.Options;

/// <summary>
/// X-Client-IP başlığını gönderebilecek iç çağıranlar (Blazor sunucusu veya başlığı ezen reverse proxy).
/// Örnek env: <c>ClientIp__TrustedProxies__0=10.0.0.5</c>, <c>ClientIp__TrustedProxyHosts__0=blazor</c>.
/// </summary>
public class ClientIpOptions
{
    public const string SectionName = "ClientIp";

    /// <summary>Başlığa güvenilecek çağıranların IP adresleri.</summary>
    public string[] TrustedProxies { get; set; } = Array.Empty<string>();

    /// <summary>
    /// DNS adları (ör. Docker Compose servis adı); IP'leri periyodik çözülür.
    /// Verilmezse compose dosyalarındaki <c>blazor</c> servisi kullanılır.
    /// </summary>
    public string[]? TrustedProxyHosts { get; set; }

    /// <summary>
    /// Loopback'ten gelen başlığa güven (Blazor ve API aynı makinede, ör. <c>dotnet run</c>).
    /// Verilmezse yalnızca Development'ta açık; üretimde aynı makinedeki bir reverse proxy
    /// başlığı ezmeden iletirse sahte IP'ye güvenilmesin.
    /// </summary>
    public bool? TrustLoopback { get; set; }
}
