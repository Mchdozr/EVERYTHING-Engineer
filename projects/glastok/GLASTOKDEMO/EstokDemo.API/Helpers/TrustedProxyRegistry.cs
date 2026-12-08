using System.Net;
using EstokDemo.API.Options;
using Microsoft.Extensions.Options;

namespace EstokDemo.API.Helpers;

/// <summary>
/// X-Client-IP başlığına güvenilen çağıranlar. GÜV-01: önceden her özel ağ adresine (10/8, 172.16/12,
/// 192.168/16) güveniliyordu; Plesk/nginx → 127.0.0.1:8080 yolunda dış istekler Docker köprüsünün ağ
/// geçidi IP'siyle (özel ağ) geldiği için saldırgan başlığı değiştirerek login limitini ve IP kilidini
/// atlatabiliyordu. Artık yalnızca yapılandırılan adresler ve çözülen host adları (varsayılan "blazor").
/// </summary>
public sealed class TrustedProxyRegistry : IDisposable
{
    private static readonly string[] DefaultHosts = ["blazor"];
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    private readonly HashSet<IPAddress> _staticAddresses;
    private readonly string[] _hostNames;
    private readonly bool _trustLoopback;
    private readonly ILogger<TrustedProxyRegistry> _logger;
    private readonly Timer? _timer;
    private volatile HashSet<IPAddress> _resolvedAddresses = new();

    public TrustedProxyRegistry(
        IOptions<ClientIpOptions> options,
        IHostEnvironment environment,
        ILogger<TrustedProxyRegistry> logger)
    {
        _logger = logger;
        var value = options.Value;
        _trustLoopback = value.TrustLoopback ?? environment.IsDevelopment();
        _hostNames = (value.TrustedProxyHosts ?? DefaultHosts)
            .Where(host => !string.IsNullOrWhiteSpace(host))
            .Select(host => host.Trim())
            .ToArray();

        _staticAddresses = new HashSet<IPAddress>();
        foreach (var entry in value.TrustedProxies)
        {
            if (IPAddress.TryParse(entry?.Trim(), out var address))
                _staticAddresses.Add(Normalize(address));
            else
                logger.LogWarning("ClientIp:TrustedProxies geçersiz IP içeriyor: {Entry}", entry);
        }

        // Container IP'leri yeniden deploy'da değişebilir; host adları arka planda tazelenir
        // (istek yolunda DNS beklenmez).
        if (_hostNames.Length > 0)
            _timer = new Timer(_ => _ = RefreshAsync(), null, TimeSpan.Zero, RefreshInterval);
    }

    public bool IsTrusted(IPAddress? remote)
    {
        if (remote is null)
            return false;

        var address = Normalize(remote);
        return (_trustLoopback && IPAddress.IsLoopback(address))
            || _staticAddresses.Contains(address)
            || _resolvedAddresses.Contains(address);
    }

    public async Task RefreshAsync()
    {
        var resolved = new HashSet<IPAddress>();
        foreach (var host in _hostNames)
        {
            try
            {
                foreach (var address in await Dns.GetHostAddressesAsync(host))
                    resolved.Add(Normalize(address));
            }
            catch (Exception ex)
            {
                // Docker dışı kurulumda "blazor" çözülmez; başlığa güvenilmez, istek kendi IP'siyle sayılır.
                _logger.LogDebug(ex, "Güvenilen proxy host adı çözülemedi: {Host}", host);
            }
        }

        _resolvedAddresses = resolved;
    }

    private static IPAddress Normalize(IPAddress address)
        => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    public void Dispose() => _timer?.Dispose();
}
