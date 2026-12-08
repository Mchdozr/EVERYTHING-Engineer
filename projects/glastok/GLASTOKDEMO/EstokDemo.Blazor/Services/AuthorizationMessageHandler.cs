using EstokDemo.Blazor.Services.Bff;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using System.Net.Http.Headers;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// HTTP DelegatingHandler that:
/// 1. Adds the Authorization header from the circuit's server-side session (GÜV-13: the token never
///    reaches the browser) — refreshing it first when it is about to expire
/// 2. On 401, refreshes the session's token and retries the original request once
/// 3. If the session is gone or the API rejects the refresh, redirects to /login
///
/// RACE-FIX: Previously this handler resolved scoped services from a freshly-created
/// child scope on every call, which gave each concurrent 401 its own instance and never saw the
/// per-circuit session. The handler now resolves services through CircuitServicesAccessor (set by
/// ServicesAccessorCircuitHandler during inbound circuit activity), so all requests within the same
/// circuit share the SAME BffTokenService. Concurrent refreshes (also from other tabs of the same
/// session) are serialized by the session lock. When called outside an active circuit (background
/// work), it falls back to a fresh scope.
/// </summary>
public class AuthorizationMessageHandler : DelegatingHandler
{
    private readonly IServiceProvider _rootServiceProvider;
    private readonly CircuitServicesAccessor _circuitServicesAccessor;

    public AuthorizationMessageHandler(
        IServiceProvider rootServiceProvider,
        CircuitServicesAccessor circuitServicesAccessor)
    {
        _rootServiceProvider = rootServiceProvider;
        _circuitServicesAccessor = circuitServicesAccessor;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // UI-03: giriş isteğinin 401'i "kullanıcı adı veya şifre hatalı" demektir, oturum süresinin
        // dolması değil. Refresh + çıkış akışına sokulunca Login bileşeni yeniden oluşuyor, hata
        // mesajı ve form kayboluyordu.
        if (IsLoginRequest(request))
            return await base.SendAsync(request, cancellationToken);

        var services = ResolveScope(out var fallbackScope);
        try
        {
            var tokens = services.GetService<BffTokenService>();
            var sentToken = tokens == null ? null : await tokens.GetAccessTokenAsync(cancellationToken);
            if (!string.IsNullOrEmpty(sentToken))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sentToken);

            var response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
                return response;

            // Oturum yok (çıkış yapılmış / başka sekmede kapatılmış / süresi dolmuş) → giriş.
            if (tokens == null || string.IsNullOrEmpty(sentToken))
            {
                DoLogout(services);
                return response;
            }

            // 401 alındı — oturumun token'ını yenile. Eş zamanlı 401'ler oturum kilidinde sıraya girer;
            // ilki yeniler, diğerleri token'ın değiştiğini görüp API'ye gitmeden yeni token'ı kullanır.
            var refreshOutcome = await tokens.RefreshAsync(sentToken, cancellationToken);
            if (refreshOutcome != TokenRefreshOutcome.Success)
            {
                // Oturum yok veya API oturumu reddetti → sürekli 401 toast yerine çıkış.
                // Geçici ağ/5xx: kullanıcıyı login'e atma, sayfa yeniden denebilir.
                if (refreshOutcome is TokenRefreshOutcome.FailedNoRefreshToken
                    or TokenRefreshOutcome.FailedSessionRejected)
                {
                    DoLogout(services);
                }

                return response;
            }

            var renewedToken = tokens.Current?.AccessToken;
            if (string.IsNullOrEmpty(renewedToken))
            {
                DoLogout(services);
                return response;
            }

            // Refresh başarılı: orijinal isteği yeni token ile bir kez tekrarla.
            response.Dispose();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", renewedToken);
            return await base.SendAsync(request, cancellationToken);
        }
        finally
        {
            fallbackScope?.Dispose();
        }
    }

    public static bool IsLoginRequest(HttpRequestMessage request)
        => request.RequestUri?.AbsolutePath.EndsWith("/api/auth/login", StringComparison.OrdinalIgnoreCase) == true;

    private static void DoLogout(IServiceProvider services)
    {
        try
        {
            if (services.GetService<AuthenticationStateProvider>() is BffAuthenticationStateProvider provider)
                provider.NotifyStateChanged();

            // Zaten giriş sayfasındayken yönlendirme döngüsü oluşturma (401 + arka plan istekleri).
            var navigation = services.GetService<NavigationManager>();
            if (navigation == null)
                return;
            var relative = navigation.ToBaseRelativePath(navigation.Uri);
            var pathOnly = relative.Split('?', '#')[0].TrimStart('/');
            if (pathOnly.Equals("login", StringComparison.OrdinalIgnoreCase)
                || pathOnly.Equals("forgot-password", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // Tam sayfa yükleme: geçersiz oturum çerezi sunucuda reddedilip silinir.
            navigation.NavigateTo("/login", forceLoad: true);
        }
        catch
        {
            // NavigationManager devre dışında (arka plan işi) başlatılmamış olabilir.
        }
    }

    /// <summary>
    /// Returns the IServiceProvider for the active Blazor circuit when available
    /// (fixing the dedup/token race), or creates a fresh scope as a fallback
    /// (e.g. handler invoked outside a circuit).
    /// </summary>
    private IServiceProvider ResolveScope(out IServiceScope? fallbackScope)
    {
        var circuitServices = _circuitServicesAccessor.Services;
        if (circuitServices != null)
        {
            fallbackScope = null;
            return circuitServices;
        }

        fallbackScope = _rootServiceProvider.CreateScope();
        return fallbackScope.ServiceProvider;
    }
}
