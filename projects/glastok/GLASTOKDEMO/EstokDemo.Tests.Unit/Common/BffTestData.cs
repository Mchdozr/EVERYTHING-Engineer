using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EstokDemo.Tests.Unit.Common;

/// <summary>GÜV-13 (BFF) testleri için oturum, JWT ve sahte API yardımcıları.</summary>
internal static class BffTestData
{
    /// <summary>İmzasız, yalnızca claim içeren JWT (arayüz imzayı doğrulamaz; API doğrular).</summary>
    public static string Jwt(DateTime expiresUtc, string role = "Admin", string name = "admin", int userId = 1)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["sub"] = userId.ToString(),
            ["unique_name"] = name,
            ["role"] = role,
            // Aynı saniyede üretilen iki token farklı olsun (yenileme "token değişti mi" diye bakar).
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["exp"] = new DateTimeOffset(DateTime.SpecifyKind(expiresUtc, DateTimeKind.Utc)).ToUnixTimeSeconds()
        });
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"eyJhbGciOiJIUzI1NiJ9.{encoded}.signature";
    }

    public static string FreshJwt(string role = "Admin") => Jwt(DateTime.UtcNow.AddMinutes(15), role);

    public static LoginResponse Login(string token, string refreshToken = "refresh-1", string role = "Admin") => new()
    {
        Token = token,
        RefreshToken = refreshToken,
        User = new UserInfo { Id = 1, Username = "admin", Email = "admin@test.local", Role = role }
    };

    public static ClaimsPrincipal CookiePrincipal(string sessionId) =>
        new(new ClaimsIdentity([new Claim(BffClaimTypes.SessionId, sessionId)], "Cookies"));

    public static BffSessionStore Store(string directory, IDataProtectionProvider? protection = null, TimeSpan? idleTimeout = null) =>
        new(protection ?? new EphemeralDataProtectionProvider(),
            Options.Create(new BffOptions { SessionDirectory = directory, IdleTimeout = idleTimeout ?? TimeSpan.FromHours(8) }),
            NullLogger<BffSessionStore>.Instance);

    public static BffTokenService Tokens(BffSessionStore store, BffAuthApiClient api, string? sessionId)
    {
        var tokens = new BffTokenService(store, api, NullLogger<BffTokenService>.Instance);
        if (sessionId != null)
            tokens.Attach(CookiePrincipal(sessionId));
        return tokens;
    }
}

/// <summary>Testlerde geçici oturum klasörü.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "glastok-bff-tests", Guid.NewGuid().ToString("N"));
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Test temizliği; kalan klasör sonraki çalıştırmayı etkilemez.
        }
    }
}

/// <summary>API'nin refresh/logout uçlarını taklit eder; çağrıları sayar.</summary>
internal sealed class FakeBffAuthApi : BffAuthApiClient
{
    private int _refreshCalls;

    public FakeBffAuthApi()
        : base(new HttpClient(), NullLogger<BffAuthApiClient>.Instance)
    {
    }

    public int RefreshCalls => Volatile.Read(ref _refreshCalls);
    public TimeSpan RefreshDelay { get; set; }
    public List<string> RefreshTokensSeen { get; } = new();
    public List<(string AccessToken, string RefreshToken)> Logouts { get; } = new();

    /// <summary>Varsayılan: her yenilemede yeni access + refresh token (API gibi döndürür).</summary>
    public Func<string, (LoginResponse? Response, bool SessionInvalid)> OnRefresh { get; set; } =
        refreshToken => (BffTestData.Login(BffTestData.FreshJwt(), refreshToken + "+"), false);

    public override async Task<(LoginResponse? Response, bool SessionInvalid)> RefreshAsync(string refreshToken)
    {
        Interlocked.Increment(ref _refreshCalls);
        lock (RefreshTokensSeen)
            RefreshTokensSeen.Add(refreshToken);
        if (RefreshDelay > TimeSpan.Zero)
            await Task.Delay(RefreshDelay);
        return OnRefresh(refreshToken);
    }

    public override Task LogoutAsync(string accessToken, string refreshToken)
    {
        lock (Logouts)
            Logouts.Add((accessToken, refreshToken));
        return Task.CompletedTask;
    }
}
