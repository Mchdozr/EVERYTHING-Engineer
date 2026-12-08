using System.Text;
using System.Text.Json;

namespace EstokDemo.Shared.Helpers;

/// <summary>Minimal JWT payload read (exp) without validating signature.</summary>
public static class JwtPayloadUtility
{
    public static DateTimeOffset? GetExpiryUtc(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt))
            return null;

        var parts = jwt.Split('.');
        if (parts.Length < 2)
            return null;

        try
        {
            var payload = PadBase64(parts[1]);
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var unix))
                return DateTimeOffset.FromUnixTimeSeconds(unix);
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static string PadBase64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return (s.Length % 4) switch
        {
            2 => s + "==",
            3 => s + "=",
            _ => s
        };
    }
}
