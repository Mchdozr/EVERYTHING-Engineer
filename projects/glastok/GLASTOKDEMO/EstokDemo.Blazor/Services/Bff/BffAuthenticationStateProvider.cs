using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace EstokDemo.Blazor.Services.Bff;

/// <summary>
/// GÜV-13: kimlik durumu sunucu tarafı oturumdan. Blazor devreyi açarken (ve yeniden bağlanırken)
/// oturum çerezinden doğrulanan kullanıcıyı <see cref="SetAuthenticationState"/> ile verir; çerezdeki
/// oturum kimliğiyle oturum bulunur, rol/izin claim'leri oturumdaki access token'dan okunur. Eskiden
/// token tarayıcıdan (sessionStorage) JS interop ile okunuyordu; artık JS'e hiç gitmez.
/// </summary>
public sealed class BffAuthenticationStateProvider : AuthenticationStateProvider, IHostEnvironmentAuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly BffTokenService _tokens;
    private readonly object _lock = new();
    private string? _cachedToken;
    private AuthenticationState? _cachedState;
    private bool _wasAuthenticated;

    public BffAuthenticationStateProvider(BffTokenService tokens)
    {
        _tokens = tokens;
    }

    public void SetAuthenticationState(Task<AuthenticationState> authenticationStateTask)
    {
        // Çerçeve tamamlanmış görev verir (Task.FromResult); yine de beklemeden okunmaz.
        if (authenticationStateTask.IsCompletedSuccessfully)
            _tokens.Attach(authenticationStateTask.Result.User);
        else
            _ = AttachWhenCompletedAsync(authenticationStateTask);

        NotifyStateChanged();
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(GetState());

    /// <summary>Giriş/yenileme/çıkış sonrası bileşenlere yeni durumu duyurur.</summary>
    public void NotifyStateChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    private AuthenticationState GetState()
    {
        var data = _tokens.Current;
        bool signedOutElsewhere;
        lock (_lock)
        {
            if (data != null)
            {
                if (_cachedState == null || !string.Equals(_cachedToken, data.AccessToken, StringComparison.Ordinal))
                {
                    var claims = JwtClaimsParser.Parse(data.AccessToken).ToList();
                    _cachedState = claims.Count == 0
                        ? Anonymous
                        : new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "bff")));
                    _cachedToken = data.AccessToken;
                }

                _wasAuthenticated = _cachedState != Anonymous;
                return _cachedState;
            }

            // Oturum başka sekmede kapatıldı / süresi doldu / API reddetti: bir kez duyurulur ki
            // AuthorizeRouteView girişe yönlendirsin.
            signedOutElsewhere = _wasAuthenticated;
            _wasAuthenticated = false;
            _cachedState = null;
            _cachedToken = null;
        }

        if (signedOutElsewhere)
            NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
        return Anonymous;
    }

    private async Task AttachWhenCompletedAsync(Task<AuthenticationState> authenticationStateTask)
    {
        try
        {
            _tokens.Attach((await authenticationStateTask).User);
            NotifyStateChanged();
        }
        catch
        {
            // Kimlik okunamazsa anonim kalınır.
        }
    }
}
