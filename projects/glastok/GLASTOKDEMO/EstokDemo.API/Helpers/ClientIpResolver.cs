using System.Net;
using System.Net.Sockets;
using System.Security.Claims;

namespace EstokDemo.API.Helpers;

public static class ClientIpResolver
{
    public const string ClientIpHeaderName = "X-Client-IP";

    public static string ResolveForLogin(HttpContext httpContext) => Resolve(httpContext);

    /// <summary>
    /// Gerçek istemci IP'si: X-Client-IP yalnızca <see cref="TrustedProxyRegistry"/>'nin güvendiği
    /// çağırandan (Blazor sunucusu / başlığı ezen proxy) gelirse kullanılır; aksi halde TCP adresi.
    /// </summary>
    public static string Resolve(HttpContext httpContext)
    {
        var remote = httpContext.Connection.RemoteIpAddress;
        var registry = httpContext.RequestServices?.GetService<TrustedProxyRegistry>();
        if (registry?.IsTrusted(remote) == true
            && httpContext.Request.Headers.TryGetValue(ClientIpHeaderName, out var values))
        {
            var forwarded = values.FirstOrDefault()?.Trim();
            if (!string.IsNullOrEmpty(forwarded) && IsPlausibleClientIp(forwarded))
                return forwarded;
        }

        return remote?.ToString() ?? "unknown-ip";
    }

    /// <summary>
    /// Rate limit bölümü (GÜV-14): kimliği doğrulanmış istekte kullanıcı, değilse gerçek istemci IP'si.
    /// Önceden limiter kimlik doğrulamadan önce çalıştığı için tüm arayüz kullanıcıları Blazor
    /// konteynerinin IP'sinde tek kotayı paylaşıyordu.
    /// </summary>
    public static string ResolveRateLimitPartition(HttpContext httpContext)
    {
        var userId = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return !string.IsNullOrEmpty(userId)
            ? $"user:{userId}"
            : $"ip:{Resolve(httpContext)}";
    }

    private static bool IsPlausibleClientIp(string ip)
    {
        return IPAddress.TryParse(ip, out var parsed)
            && (parsed.AddressFamily == AddressFamily.InterNetwork
                || parsed.AddressFamily == AddressFamily.InterNetworkV6);
    }
}
