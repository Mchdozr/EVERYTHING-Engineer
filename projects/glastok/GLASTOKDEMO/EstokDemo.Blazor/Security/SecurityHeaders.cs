namespace EstokDemo.Blazor.Security;

/// <summary>
/// GÜV-13: arayüz HTML yanıtları için Content-Security-Policy ve güvenlik başlıkları. Satır içi
/// script'e izin verilmez (App.razor'daki script'ler dosyalara taşındı); bir XSS açığında
/// enjekte edilen script çalışmaz, token'a erişemez. Satır içi stil, bileşenlerdeki style
/// öznitelikleri ve Blazor'un yeniden bağlanma penceresi için açık.
/// </summary>
public static class SecurityHeaders
{
    public static string ContentSecurityPolicy(HttpRequest request)
    {
        // Blazor Server bağlantısı (SignalR WebSocket). 'self' modern tarayıcılarda ws/wss'yi kapsar;
        // eski tarayıcılar için aynı host açıkça yazılır.
        var socket = request.Host.HasValue
            ? $" wss://{request.Host.Value} ws://{request.Host.Value}"
            : string.Empty;

        return string.Join("; ",
            "default-src 'self'",
            "script-src 'self'",
            "style-src 'self' 'unsafe-inline'",
            "img-src 'self' data: blob:",
            "font-src 'self' data:",
            $"connect-src 'self'{socket}",
            "manifest-src 'self'",
            "worker-src 'self'",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            "frame-ancestors 'none'");
    }

    public static void Apply(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["Content-Security-Policy"] = ContentSecurityPolicy(context.Request);
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    }
}
