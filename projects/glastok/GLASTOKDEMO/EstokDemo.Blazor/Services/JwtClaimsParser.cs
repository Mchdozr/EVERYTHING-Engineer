using System.Security.Claims;
using System.Text.Json;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// API'nin verdiği JWT'den arayüzün kullandığı claim'ler (kimlik, ad, rol, izinler, exp). Token
/// imzası API tarafından doğrulanır; burada yalnızca okunur. GÜV-13: token artık tarayıcıda değil,
/// sunucu tarafı oturumda tutulur; çözümleme eski JwtAuthenticationStateProvider'dan aynen taşındı.
/// </summary>
public static class JwtClaimsParser
{
    /// <summary>
    /// Süre uzatma yalnızca exp değiştirir. Rol, izin veya kullanıcı değişmediyse arayüz
    /// kimlik durumunu yeniden duyurmamalı; aksi halde ana sayfa iskelete düşer.
    /// </summary>
    public static bool AuthorizationChanged(string? previousJwt, string? nextJwt)
    {
        return Fingerprint(previousJwt) != Fingerprint(nextJwt);
    }

    private static string Fingerprint(string? jwt)
    {
        if (string.IsNullOrEmpty(jwt))
            return string.Empty;

        return string.Join(
            '\n',
            Parse(jwt)
                .Where(claim => claim.Type != "exp")
                .OrderBy(claim => claim.Type, StringComparer.Ordinal)
                .ThenBy(claim => claim.Value, StringComparer.Ordinal)
                .Select(claim => claim.Type + "=" + claim.Value));
    }

    public static DateTime? GetExpiryUtc(IEnumerable<Claim> claims)
    {
        var expClaim = claims.FirstOrDefault(c => c.Type == "exp")?.Value;
        if (string.IsNullOrEmpty(expClaim))
            return null;
        if (!long.TryParse(expClaim, out var unixSeconds))
            return null;
        return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
    }

    /// <summary>
    /// Parse claims from a JWT token
    /// </summary>
    public static IEnumerable<Claim> Parse(string jwt)
    {
        var claims = new List<Claim>();

        try
        {
            var payload = jwt.Split('.')[1];
            var jsonBytes = ParseBase64WithoutPadding(payload);
            var keyValuePairs = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(jsonBytes);

            if (keyValuePairs == null)
                return claims;

            // Extract standard claims
            if (keyValuePairs.TryGetValue("sub", out var sub))
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, GetStringValue(sub)));
            }

            // Name claim — accept short names AND full ASP.NET schema URI
            // (the API issues tokens with the long-form ClaimTypes.Name URI,
            // so without this fallback Identity.Name was null and the
            // sidebar avatar fell back to "??").
            if (keyValuePairs.TryGetValue("unique_name", out var uniqueName))
            {
                claims.Add(new Claim(ClaimTypes.Name, GetStringValue(uniqueName)));
            }
            else if (keyValuePairs.TryGetValue("name", out var name))
            {
                claims.Add(new Claim(ClaimTypes.Name, GetStringValue(name)));
            }
            else if (keyValuePairs.TryGetValue(ClaimTypes.Name, out var longName))
            {
                claims.Add(new Claim(ClaimTypes.Name, GetStringValue(longName)));
            }

            if (keyValuePairs.TryGetValue("email", out var email))
            {
                claims.Add(new Claim(ClaimTypes.Email, GetStringValue(email)));
            }
            else if (keyValuePairs.TryGetValue(ClaimTypes.Email, out var longEmail))
            {
                claims.Add(new Claim(ClaimTypes.Email, GetStringValue(longEmail)));
            }

            if (keyValuePairs.TryGetValue(ClaimTypes.NameIdentifier, out var longNameId))
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, GetStringValue(longNameId)));
            }

            // Extract role claim - handle both single and multiple roles
            if (keyValuePairs.TryGetValue("role", out var role))
            {
                if (role.ValueKind == JsonValueKind.Array)
                {
                    foreach (var r in role.EnumerateArray())
                    {
                        claims.Add(new Claim(ClaimTypes.Role, GetStringValue(r)));
                    }
                }
                else
                {
                    claims.Add(new Claim(ClaimTypes.Role, GetStringValue(role)));
                }
            }

            // Also check for "roles" (plural)
            if (keyValuePairs.TryGetValue("roles", out var roles))
            {
                if (roles.ValueKind == JsonValueKind.Array)
                {
                    foreach (var r in roles.EnumerateArray())
                    {
                        claims.Add(new Claim(ClaimTypes.Role, GetStringValue(r)));
                    }
                }
                else
                {
                    claims.Add(new Claim(ClaimTypes.Role, GetStringValue(roles)));
                }
            }

            // Check for ASP.NET Core identity role claim format
            if (keyValuePairs.TryGetValue("http://schemas.microsoft.com/ws/2008/06/identity/claims/role", out var aspNetRole))
            {
                if (aspNetRole.ValueKind == JsonValueKind.Array)
                {
                    foreach (var r in aspNetRole.EnumerateArray())
                    {
                        claims.Add(new Claim(ClaimTypes.Role, GetStringValue(r)));
                    }
                }
                else
                {
                    claims.Add(new Claim(ClaimTypes.Role, GetStringValue(aspNetRole)));
                }
            }

            // Add user ID if present
            if (keyValuePairs.TryGetValue("userId", out var userId))
            {
                claims.Add(new Claim("userId", GetStringValue(userId)));
            }

            // Add permissions claim
            if (keyValuePairs.TryGetValue("permissions", out var permissions))
            {
                claims.Add(new Claim("permissions", GetStringValue(permissions)));
            }

            // Pass through the JWT "exp" claim so the in-memory cache can compute
            // a real expiry. Without this the cache lives forever (until logout).
            if (keyValuePairs.TryGetValue("exp", out var exp))
            {
                claims.Add(new Claim("exp", GetStringValue(exp)));
            }
        }
        catch
        {
            // If parsing fails, return empty claims
        }

        return claims;
    }

    /// <summary>
    /// Parse Base64 string without padding
    /// </summary>
    private static byte[] ParseBase64WithoutPadding(string base64)
    {
        switch (base64.Length % 4)
        {
            case 2: base64 += "=="; break;
            case 3: base64 += "="; break;
        }
        return Convert.FromBase64String(base64.Replace('-', '+').Replace('_', '/'));
    }

    /// <summary>
    /// Safely extract string value from JsonElement with type validation
    /// </summary>
    private static string GetStringValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => string.Empty,
            _ => element.ToString()
        };
    }
}
