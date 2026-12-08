using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using EstokDemo.Shared.Services;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// Kullanıcıya tek tip, sakin hata metni + kısa referans kodu; tam ayrıntı sunucu loglarında.
/// </summary>
public sealed class UiErrorHelper(ILogger<UiErrorHelper> logger)
{
    public string Format(Exception ex, LocalizationService L, string operationCode, string? headline = null)
    {
        var refId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..8];
        logger.LogError(ex, "UI hata [{Operation}] Ref={Ref}", operationCode, refId);

        var body = BuildBody(ex, L, refId);
        if (string.IsNullOrWhiteSpace(headline))
            return body;

        return string.Format(L.T("errors.headlineBody"), headline.Trim(), body);
    }

    private static string BuildBody(Exception ex, LocalizationService L, string refId)
    {
        if (ex is OperationCanceledException)
            return L.T("errors.canceled");

        if (ex is TaskCanceledException tce && tce.InnerException == null)
            return string.Format(L.T("errors.timeoutWithRef"), refId);

        if (IndicatesUnauthorized(ex))
            return string.Format(L.T("errors.unauthorizedWithRef"), refId);

        if (IndicatesNetworkOrTransport(ex))
            return string.Format(L.T("errors.networkWithRef"), refId);

        var detail = PickUserSafeDetail(ex);
        if (!string.IsNullOrEmpty(detail))
            return string.Format(L.T("errors.serverDetailWithRef"), detail, refId);

        return string.Format(L.T("errors.genericWithRef"), refId);
    }

    private static bool IndicatesUnauthorized(Exception ex)
    {
        foreach (var e in Chain(ex))
        {
            if (e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden })
                return true;
            if (e is InvalidOperationException ioe
                && (ioe.Message.Contains("401", StringComparison.Ordinal)
                    || ioe.Message.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase)
                    || ioe.Message.Contains("403", StringComparison.Ordinal)
                    || ioe.Message.Contains("Forbidden", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    private static bool IndicatesNetworkOrTransport(Exception ex)
    {
        foreach (var e in Chain(ex))
        {
            if (e is InvalidOperationException)
                return false;
            if (e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden })
                return false;
            // UI-07: HTTP yanıtı alındıysa (ApiException / EnsureSuccessStatusCode) sunucuya ulaşılmıştır;
            // API'nin 4xx/5xx mesajı gösterilmeli. Yalnızca ağ geçidi hataları "ulaşılamadı" sayılır.
            if (e is HttpRequestException { StatusCode: { } status })
                return status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
            if (e is HttpRequestException httpEx && IsWrappedApiClientError(httpEx))
                continue;
            if (e is HttpRequestException)
                return true;
            var m = e.Message;
            if (m.Contains("API'ye erişilemedi", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Bağlantı", StringComparison.OrdinalIgnoreCase) && m.Contains("reddedildi", StringComparison.OrdinalIgnoreCase)
                || m.Contains("No connection could be made", StringComparison.OrdinalIgnoreCase)
                || m.Contains("connection refused", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Name or service not known", StringComparison.OrdinalIgnoreCase)
                || m.Contains("The request was canceled", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>ApiService 4xx/5xx yanıtlarını HttpRequestException ile sardığında ağ hatası sayma.</summary>
    private static bool IsWrappedApiClientError(HttpRequestException ex)
    {
        var m = ex.Message;
        return m.Contains("olusturulamadi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("oluşturulamadı", StringComparison.OrdinalIgnoreCase)
            || m.Contains("guncellenemedi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("güncellenemedi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("degistirilemedi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("değiştirilemedi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("silinemedi", StringComparison.OrdinalIgnoreCase)
            || m.Contains("Izinler", StringComparison.OrdinalIgnoreCase)
            || m.Contains("İzinler", StringComparison.OrdinalIgnoreCase)
            || m.Contains("Status:", StringComparison.OrdinalIgnoreCase)
            || m.Contains("HTTP ", StringComparison.OrdinalIgnoreCase);
    }

    private static string? PickUserSafeDetail(Exception ex)
    {
        foreach (var e in Chain(ex).Reverse())
        {
            if (TryClean(e.Message, out var a))
                return a;
        }

        foreach (var e in Chain(ex))
        {
            var idx = e.Message.IndexOf(':');
            if (idx <= 0 || idx >= e.Message.Length - 2)
                continue;
            var tail = e.Message[(idx + 1)..].Trim();
            if (TryClean(tail, out var b))
                return b;
        }

        return null;
    }

    private static bool TryClean(string raw, out string cleaned)
    {
        cleaned = "";
        var s = raw.Trim();
        if (s.Length < 3 || s.Length > 420)
            return false;

        if (!LooksUserFacing(s))
            return false;

        cleaned = CollapseWhitespace(s);
        return true;
    }

    private static bool LooksUserFacing(string s)
    {
        var lower = s.ToLowerInvariant();
        if (lower.Contains("system.") || lower.Contains("microsoft.")
            || lower.Contains("sqlexception") || lower.Contains("dbupdate"))
            return false;
        if (lower.Contains("nullreference") || lower.Contains("object reference not set"))
            return false;
        if (lower.Contains("   at ") || lower.Contains("\tat ") || lower.Contains("line "))
            return false;
        if (lower.Contains("hresult") || lower.Contains("socketexception"))
            return false;
        if (lower.Contains("response status code does not indicate success"))
            return false;
        if (lower.StartsWith("the ") && (lower.Contains("http") || lower.Contains("ssl") || lower.Contains("request")))
            return false;

        return true;
    }

    private static string CollapseWhitespace(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch))
            {
                space = true;
                continue;
            }
            if (space && sb.Length > 0)
                sb.Append(' ');
            space = false;
            sb.Append(ch);
        }
        var t = sb.ToString().Trim();
        return t.Length > 280 ? t[..277] + "…" : t;
    }

    /// <summary>
    /// Ana sayfa yüklemesi: ağ kopması, zaman aşımı ve sekme uyanırken gelen tek seferlik 401.
    /// Kalıcı oturum hatası ancak yeniden denemeler de düşerse gösterilir.
    /// </summary>
    public static bool IsRecoverableDashboardFailure(Exception ex)
    {
        if (ex is OperationCanceledException or TimeoutException)
            return true;

        if (IndicatesUnauthorized(ex))
            return true;

        return IsTransientConnectivityFailure(ex);
    }

    /// <summary>Deploy/API restart, timeout, 502/503 gibi geçici durumlarda yeniden deneme için.</summary>
    public static bool IsTransientConnectivityFailure(Exception ex)
    {
        if (ex is OperationCanceledException)
            return false;

        foreach (var e in Chain(ex))
        {
            if (e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden })
                return false;

            if (e is HttpRequestException httpEx)
            {
                if (httpEx.StatusCode is HttpStatusCode.RequestTimeout
                    or HttpStatusCode.BadGateway
                    or HttpStatusCode.ServiceUnavailable
                    or HttpStatusCode.GatewayTimeout)
                    return true;

                if (IsWrappedApiClientError(httpEx))
                    return false;

                if (httpEx.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError)
                    return false;
            }

            if (e is TaskCanceledException)
                return true;
        }

        return IndicatesNetworkOrTransport(ex);
    }

    private static IEnumerable<Exception> Chain(Exception ex)
    {
        var pending = new Queue<Exception>();
        pending.Enqueue(ex);
        var seen = new HashSet<Exception>();

        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!seen.Add(current))
                continue;

            yield return current;

            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                    pending.Enqueue(inner);
            }

            if (current.InnerException != null)
                pending.Enqueue(current.InnerException);
        }
    }
}
