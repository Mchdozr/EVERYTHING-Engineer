using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;

namespace EstokDemo.Blazor.Services.Bff;

/// <summary>
/// GÜV-13 (Backend-for-Frontend): token'lar Blazor sunucusundaki oturumda; tarayıcı yalnızca şifreli,
/// HttpOnly bir oturum çerezi taşır. Giriş devrede (circuit) yapılır, çerez tek kullanımlık biletle
/// <c>/bff/complete-login</c> üzerinden alınır; sayfalar ve indirmeler HTTP seviyesinde çerezle korunur.
/// </summary>
public static class BffSetup
{
    /// <summary>
    /// Oturum uç noktaları bu başlığı ister: özel başlık başka sitenin isteğinde CORS ön kontrolü
    /// gerektirir ve reddedilir (CSRF / giriş CSRF'i).
    /// </summary>
    public const string RequestHeader = "X-Glastok-Bff";

    public static void AddBff(this WebApplicationBuilder builder, string apiBaseUrl)
    {
        var section = builder.Configuration.GetSection(BffOptions.SectionName);
        builder.Services.Configure<BffOptions>(section);
        var options = section.Get<BffOptions>() ?? new BffOptions();

        builder.Services.AddSingleton<BffSessionStore>();
        builder.Services.AddScoped<BffTokenService>();
        builder.Services.AddScoped<BffAuthenticationStateProvider>();
        builder.Services.AddScoped<AuthenticationStateProvider>(
            sp => sp.GetRequiredService<BffAuthenticationStateProvider>());

        // Çerez kabı kapalı: IHttpClientFactory işleyicileri kullanıcılar arasında paylaşır; API'nin
        // giriş/yenileme yanıtındaki çerezler başka kullanıcının isteğine eklenmesin.
        builder.Services.AddHttpClient<BffAuthApiClient>(client =>
            {
                client.BaseAddress = new Uri(apiBaseUrl);
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false })
            .AddHttpMessageHandler<ClientIpForwardingHandler>();

        var secureCookie = options.SecureCookie ?? !builder.Environment.IsDevelopment();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(cookie =>
            {
                cookie.Cookie.Name = options.CookieName;
                cookie.Cookie.HttpOnly = true;
                cookie.Cookie.SameSite = SameSiteMode.Lax;
                cookie.Cookie.SecurePolicy = secureCookie ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                cookie.Cookie.IsEssential = true;
                cookie.ExpireTimeSpan = options.IdleTimeout;
                cookie.SlidingExpiration = true;
                cookie.LoginPath = "/login";
                cookie.ReturnUrlParameter = "returnUrl";
                cookie.Events = CreateCookieEvents();
            });
        builder.Services.AddAuthorization();
    }

    public static void MapBffEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/bff/complete-login", CompleteLoginAsync).AllowAnonymous().DisableAntiforgery();
        endpoints.MapPost("/bff/logout", LogoutAsync).AllowAnonymous().DisableAntiforgery();
    }

    /// <summary>Girişe dönüş adresi göreli: ters vekil Host/şema başlıklarını iletmese de doğru çalışır.</summary>
    public static string LoginRedirect(HttpRequest request) =>
        "/login?returnUrl=" + Uri.EscapeDataString($"{request.PathBase}{request.Path}{request.QueryString}");

    private static async Task<IResult> CompleteLoginAsync(HttpContext context, BffSessionStore store)
    {
        if (!IsSameOriginCall(context.Request))
            return Results.BadRequest();

        CompleteLoginRequest? body;
        try
        {
            body = await context.Request.ReadFromJsonAsync<CompleteLoginRequest>(context.RequestAborted);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return Results.BadRequest();
        }

        var ticket = store.RedeemTicket(body?.Ticket);
        if (ticket == null)
            return Results.Unauthorized();

        var claims = new List<Claim> { new(BffClaimTypes.SessionId, ticket.Session.Id) };
        if (ticket.Session.Data.User is { } user)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)));
            claims.Add(new Claim(ClaimTypes.Name, user.Username));
        }

        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = ticket.Persistent });
        return Results.NoContent();
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, BffTokenService tokens)
    {
        if (!IsSameOriginCall(context.Request))
            return Results.BadRequest();

        // Devre çıkışı oturumu zaten kapatmış olur; doğrudan çağrıda da refresh token iptal edilir.
        tokens.Attach(context.User);
        await tokens.SignOutAsync();
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.NoContent();
    }

    private static bool IsSameOriginCall(HttpRequest request)
    {
        if (!request.Headers.ContainsKey(RequestHeader))
            return false;
        // Sec-Fetch-Site gönderen tarayıcılarda başka siteden gelen istek ayrıca reddedilir.
        var site = request.Headers["Sec-Fetch-Site"].ToString();
        return site.Length == 0 || site == "same-origin";
    }

    private static CookieAuthenticationEvents CreateCookieEvents() => new()
    {
        // Oturum sunucuda yoksa (çıkış, hareketsizlik, API reddi) çerez geçersizdir ve silinir.
        OnValidatePrincipal = async context =>
        {
            var store = context.HttpContext.RequestServices.GetRequiredService<BffSessionStore>();
            if (store.Get(context.Principal?.FindFirst(BffClaimTypes.SessionId)?.Value) != null)
                return;
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        },
        OnRedirectToLogin = context =>
        {
            if (IsNonPageRequest(context.Request))
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else
                context.Response.Redirect(LoginRedirect(context.Request));
            return Task.CompletedTask;
        },
        OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        },
    };

    // İndirme ve oturum uç noktaları fetch ile çağrılır: giriş sayfasına yönlendirme yerine 401 (aksi
    // halde giriş sayfasının HTML'i dosya diye kaydedilirdi).
    private static bool IsNonPageRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/downloads") || request.Path.StartsWithSegments("/bff");

    private sealed record CompleteLoginRequest(string? Ticket);
}
