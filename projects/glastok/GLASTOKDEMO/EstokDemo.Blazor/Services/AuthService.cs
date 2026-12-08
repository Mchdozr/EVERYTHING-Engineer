using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Shared.DTOs;
using EstokDemo.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// Giriş/çıkış ve oturum işlemleri. GÜV-13: token'lar tarayıcıya hiç gitmez; sunucu tarafı oturumda
/// (BffSessionStore) tutulur, tarayıcı yalnızca HttpOnly oturum çerezini taşır.
/// </summary>
public class AuthService
{
    private readonly ApiService _apiService;
    private readonly IJSRuntime _jsRuntime;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly BffSessionStore _sessions;
    private readonly BffTokenService _tokens;
    private readonly ILogger<AuthService> _logger;
    private readonly EstokDemo.Shared.Services.LocalizationService _localization;

    public AuthService(
        ApiService apiService,
        IJSRuntime jsRuntime,
        AuthenticationStateProvider authStateProvider,
        BffSessionStore sessions,
        BffTokenService tokens,
        ILogger<AuthService> logger,
        EstokDemo.Shared.Services.LocalizationService localization)
    {
        _apiService = apiService;
        _jsRuntime = jsRuntime;
        _authStateProvider = authStateProvider;
        _sessions = sessions;
        _tokens = tokens;
        _logger = logger;
        _localization = localization;
    }

    /// <summary>
    /// API'de giriş yapar ve sunucu tarafı oturumu açar. Dönen tek kullanımlık bilet tarayıcıya verilir;
    /// tarayıcı oturum çerezini bununla alır (glasstockAuth.completeLogin → /bff/complete-login).
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage, string? Ticket)> LoginAsync(LoginRequest request)
    {
        try
        {
            var response = await _apiService.LoginAsync(request.Username, request.Password);

            if (response == null || string.IsNullOrEmpty(response.Token))
            {
                return (false, _localization.T("login.failed"), null);
            }

            var session = _sessions.Create(response);
            return (true, null, _sessions.IssueTicket(session.Id, request.RememberMe));
        }
        catch (HttpRequestException ex)
        {
            var message = ex.Message;
            if (message.Contains("401") || message.Contains("Unauthorized"))
            {
                return (false, _localization.T("login.error.invalid"), null);
            }
            if (message.Contains("429") || message.Contains("TooManyRequests")
                || message.Contains("Çok fazla", StringComparison.OrdinalIgnoreCase))
            {
                return (false, message, null);
            }
            _logger.LogWarning(ex, "Login HTTP hatası. Username: {Username}", request.Username);
            return (false, _localization.T("login.error.network"), null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Login akışında beklenmeyen hata. Username: {Username}", request.Username);
            return (false, _localization.T("login.error.unexpected"), null);
        }
    }

    /// <summary>
    /// Çıkış: API'de bu oturumun refresh token'ı iptal edilir (GÜV-15), sunucu tarafı oturum silinir,
    /// tarayıcıdaki oturum çerezi silinir. Çağıran ardından /login'e tam sayfa yönlendirir.
    /// </summary>
    public async Task LogoutAsync()
    {
        await _tokens.SignOutAsync();

        try
        {
            await _jsRuntime.InvokeVoidAsync("glasstockAuth.logout");
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            // Çerez silinemese de oturum sunucuda yok; sonraki istekte çerez reddedilip silinir.
            _logger.LogDebug(ex, "Oturum çerezi tarayıcıdan silinemedi");
        }
    }

    /// <summary>
    /// Sessiz yenileme (SessionExpiryWarning). Başka bir sekme az önce yenilediyse API'ye gidilmez.
    /// </summary>
    public async Task<TokenRefreshOutcome> RefreshAsync()
    {
        var current = _tokens.Current;
        if (current == null)
            return TokenRefreshOutcome.FailedNoRefreshToken;

        var previousToken = current.AccessToken;
        var outcome = await _tokens.RefreshAsync(previousToken);
        if (outcome == TokenRefreshOutcome.Success
            && _authStateProvider is BffAuthenticationStateProvider provider
            && JwtClaimsParser.AuthorizationChanged(previousToken, _tokens.Current?.AccessToken))
        {
            provider.NotifyStateChanged();
        }
        return outcome;
    }

    /// <summary>Girişte API'nin döndürdüğü kullanıcı bilgisi (sunucu tarafı oturumdan).</summary>
    public Task<UserInfo?> GetCurrentUserAsync() => Task.FromResult(_tokens.Current?.User);

    public async Task<bool> IsAuthenticatedAsync()
    {
        var state = await _authStateProvider.GetAuthenticationStateAsync();
        return state.User.Identity?.IsAuthenticated == true;
    }

    /// <summary>
    /// Devre başında bir kez (CircuitAuthGate). Oturum devre açılırken çerezden bağlanır; burada yalnızca
    /// sekme uzun süre kapalı kaldıysa süresi dolan access token ilk API çağrısından önce yenilenir.
    /// </summary>
    public async Task InitializeAsync()
    {
        try
        {
            await _tokens.GetAccessTokenAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Oturum hazırlığı başarısız");
        }
    }
}
