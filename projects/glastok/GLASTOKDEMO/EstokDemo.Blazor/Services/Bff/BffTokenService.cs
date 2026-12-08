using System.Security.Claims;

namespace EstokDemo.Blazor.Services.Bff;

/// <summary>Oturum çerezindeki claim'ler (çerez şifreli; token içermez).</summary>
public static class BffClaimTypes
{
    public const string SessionId = "glastok_sid";
}

/// <summary>
/// GÜV-13: devre (circuit) veya HTTP isteği başına oturum erişimi — hangi sunucu tarafı oturuma bağlı
/// olunduğu, güncel access token, sessiz yenileme ve çıkış. Aynı oturumu birden çok sekme paylaşır;
/// API refresh token'ı her yenilemede döndürüp eskisinin tekrar kullanımında kullanıcının tüm
/// oturumlarını kapattığından yenileme ve çıkış oturum kilidi altında yapılır.
/// </summary>
public sealed class BffTokenService
{
    /// <summary>Süresine bundan az kalan access token istekten önce yenilenir (401 turu yaşanmasın).</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    private readonly BffSessionStore _store;
    private readonly BffAuthApiClient _api;
    private readonly ILogger<BffTokenService> _logger;
    private string? _sessionId;

    public BffTokenService(BffSessionStore store, BffAuthApiClient api, ILogger<BffTokenService> logger)
    {
        _store = store;
        _api = api;
        _logger = logger;
    }

    public string? SessionId => _sessionId;

    /// <summary>Oturum hâlâ geçerliyse verisi (token'lar, kullanıcı); yoksa null.</summary>
    public BffSessionData? Current => _store.Get(_sessionId)?.Data;

    public void Attach(ClaimsPrincipal? principal) =>
        _sessionId = principal?.FindFirst(BffClaimTypes.SessionId)?.Value is { Length: > 0 } id ? id : null;

    /// <summary>API çağrısı için access token; süresi dolmak üzereyse önce yenilenir.</summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        var data = Current;
        if (data == null)
            return null;
        if (data.AccessTokenExpiresUtc - DateTime.UtcNow > RefreshMargin)
            return data.AccessToken;

        // Geçici hatada eldeki token denenir; API 401 dönerse AuthorizationMessageHandler yeniden dener.
        await RefreshAsync(data.AccessToken, cancellationToken);
        return Current?.AccessToken;
    }

    /// <summary>
    /// <paramref name="staleAccessToken"/> yerine yeni token alır. Kilit beklenirken başka bir sekme
    /// yenilediyse API'ye gidilmez (token zaten değişmiştir). Oturum reddedilirse silinir.
    /// </summary>
    public async Task<TokenRefreshOutcome> RefreshAsync(string staleAccessToken, CancellationToken cancellationToken = default)
    {
        var session = _store.Get(_sessionId);
        if (session == null)
            return TokenRefreshOutcome.FailedNoRefreshToken;

        await session.RefreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_store.Get(session.Id) == null)
                return TokenRefreshOutcome.FailedSessionRejected;
            if (!string.Equals(session.Data.AccessToken, staleAccessToken, StringComparison.Ordinal))
                return TokenRefreshOutcome.Success;

            var (renewed, outcome) = await RenewAsync(session.Data);
            if (renewed != null)
                _store.Update(session, renewed);
            else if (outcome == TokenRefreshOutcome.FailedSessionRejected)
                _store.Remove(session.Id);
            return outcome;
        }
        finally
        {
            session.RefreshLock.Release();
        }
    }

    /// <summary>
    /// Oturumu kapatır: API'de bu oturumun refresh token'ı iptal edilir (GÜV-15), sunucu tarafı oturum
    /// silinir. Çerez ayrıca <c>/bff/logout</c> ile silinir; silinemese de oturum artık geçersizdir.
    /// </summary>
    public async Task SignOutAsync()
    {
        var session = _store.Get(_sessionId);
        if (session == null)
            return;

        await session.RefreshLock.WaitAsync();
        try
        {
            if (_store.Get(session.Id) == null)
                return;
            _store.Remove(session.Id);

            // Çıkış uç noktası geçerli access token ister; süresi dolduysa önce yenilenir.
            var data = session.Data;
            if (data.AccessTokenExpiresUtc - DateTime.UtcNow <= RefreshMargin)
            {
                var (renewed, _) = await RenewAsync(data);
                if (renewed == null)
                    return;
                data = renewed;
            }

            await _api.LogoutAsync(data.AccessToken, data.RefreshToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sunucuya ulaşılamasa da yerel çıkış tamamlanır.
            _logger.LogWarning(ex, "Sunucu tarafı çıkış (refresh token iptali) başarısız");
        }
        finally
        {
            session.RefreshLock.Release();
        }
    }

    private async Task<(BffSessionData? Renewed, TokenRefreshOutcome Outcome)> RenewAsync(BffSessionData data)
    {
        if (string.IsNullOrEmpty(data.RefreshToken))
            return (null, TokenRefreshOutcome.FailedSessionRejected);

        var (response, sessionInvalid) = await _api.RefreshAsync(data.RefreshToken);
        if (response is { Token.Length: > 0 })
            return (BffSessionStore.ToData(response, data, DateTime.UtcNow), TokenRefreshOutcome.Success);

        return (null, sessionInvalid ? TokenRefreshOutcome.FailedSessionRejected : TokenRefreshOutcome.FailedTransient);
    }
}
