using System.Net;

namespace EstokDemo.API.Services;

public interface IUrlValidationService
{
    bool ValidateUrl(string url, out string? errorMessage);
    Task<(bool IsValid, string? ErrorMessage)> ValidateUrlAsync(string url);
}

public class UrlValidationService : IUrlValidationService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<UrlValidationService> _logger;
    private readonly HashSet<string> _allowedDomains;

    public UrlValidationService(IConfiguration configuration, ILogger<UrlValidationService> logger)
    {
        _configuration = configuration;
        _logger = logger;

        // Load allowed domains from configuration
        var allowedDomains = _configuration.GetSection("ScraperSettings:AllowedDomains").Get<string[]>();
        _allowedDomains = new HashSet<string>(
            allowedDomains ?? new[] { "ledarabul.com", "www.ledarabul.com" },
            StringComparer.OrdinalIgnoreCase);
    }

    [Obsolete("Use ValidateUrlAsync — sync API exhausts thread pool under load.")]
    public bool ValidateUrl(string url, out string? errorMessage)
    {
        // Sync API kept for back-compat. Tüm aktif çağrılar async sürüme taşındı.
        var task = Task.Run(async () => await ValidateUrlAsync(url).ConfigureAwait(false));
        var (isValid, error) = task.GetAwaiter().GetResult();
        errorMessage = error;
        return isValid;
    }

    public async Task<(bool IsValid, string? ErrorMessage)> ValidateUrlAsync(string url)
    {
        // Check if URL is valid
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            _logger.LogWarning("Invalid URL format: {Url}", url);
            return (false, "Geçersiz URL formatı.");
        }

        // Enforce HTTPS only
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            _logger.LogWarning("Non-HTTPS URL rejected: {Url}", url);
            return (false, "Sadece HTTPS protokolü desteklenmektedir.");
        }

        // Check against domain whitelist
        if (!_allowedDomains.Contains(uri.Host))
        {
            _logger.LogWarning("Domain not in whitelist: {Host}, URL: {Url}", uri.Host, url);
            return (false, $"Bu domain izinli değil: {uri.Host}. İzinli domainler: {string.Join(", ", _allowedDomains)}");
        }

        // Block private IP addresses (SSRF protection)
        if (await IsPrivateOrReservedAddressAsync(uri.Host))
        {
            _logger.LogWarning("Private/reserved IP blocked: {Host}, URL: {Url}", uri.Host, url);
            return (false, "Yerel veya özel IP adreslerine erişim engellendi.");
        }

        _logger.LogInformation("URL validated successfully: {Url}", url);
        return (true, null);
    }

    private async Task<bool> IsPrivateOrReservedAddressAsync(string host)
    {
        if (IPAddress.TryParse(host, out var ipAddress))
        {
            return IsPrivateOrReservedIp(ipAddress);
        }

        // CancellationToken'i Dns API'sine geçir — eski Task.WhenAny kalıbı zaman aşımında
        // DNS task'i fire-and-forget bırakıp socket sızıntısı yaratıyordu.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cts.Token);
            foreach (var address in addresses)
            {
                if (IsPrivateOrReservedIp(address))
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // SSRF: Fail-CLOSED — DNS timeout durumunda host'u "private" sayip URL'i reddet.
            // Eski davranis (return false = "private degil") timeout/down DNS ile bypass yaratiyordu.
            _logger.LogWarning("DNS resolution timeout for host: {Host}; treating as private (fail-closed)", host);
            return true;
        }
        catch (Exception ex)
        {
            // SSRF: Fail-CLOSED — herhangi bir DNS hatasinda da reddet.
            _logger.LogWarning(ex, "DNS resolution failed for host: {Host}; treating as private (fail-closed)", host);
            return true;
        }

        return false;
    }

    private bool IsPrivateOrReservedIp(IPAddress ipAddress)
    {
        var bytes = ipAddress.GetAddressBytes();

        // IPv4 checks
        if (bytes.Length == 4)
        {
            // 10.0.0.0/8 - Private
            if (bytes[0] == 10)
                return true;

            // 172.16.0.0/12 - Private
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                return true;

            // 192.168.0.0/16 - Private
            if (bytes[0] == 192 && bytes[1] == 168)
                return true;

            // 127.0.0.0/8 - Loopback
            if (bytes[0] == 127)
                return true;

            // 0.0.0.0/8 - This network
            if (bytes[0] == 0)
                return true;

            // 169.254.0.0/16 - Link-local
            if (bytes[0] == 169 && bytes[1] == 254)
                return true;

            // 224.0.0.0/4 - Multicast
            if (bytes[0] >= 224 && bytes[0] <= 239)
                return true;

            // 240.0.0.0/4 - Reserved
            if (bytes[0] >= 240)
                return true;
        }

        // IPv6 loopback (::1)
        if (ipAddress.Equals(IPAddress.IPv6Loopback))
            return true;

        // IPv6 link-local (fe80::/10)
        if (bytes.Length == 16 && bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80)
            return true;

        return false;
    }
}
