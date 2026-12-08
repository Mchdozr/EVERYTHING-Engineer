using EstokDemo.Blazor.Components;
using EstokDemo.Blazor.Configuration;
using EstokDemo.Blazor.Services;
using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Shared.Services;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Net.Http.Headers;
using Polly;
using Polly.Extensions.Http;
using System.IO.Compression;
using System.Text.RegularExpressions;
using AuthenticationHeaderValue = System.Net.Http.Headers.AuthenticationHeaderValue;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SessionExpiryOptions>(
    builder.Configuration.GetSection(SessionExpiryOptions.SectionName));

// Caddy/Nginx Docker köprüsü Loopback değil — KnownProxies yalnızca loopback ise
// X-Forwarded-Proto güvenilmez; UseHttpsRedirection "https port" uyarısı / hatalı şema.
// Blazor'a yalnızca reverse proxy erişiyorsa (Hostinger + compose) bu yapı güvenlidir.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Blazor circuit: üretimde varsayılan olarak istemciye stack trace gitmez.
// Yerel/teşhis: Development veya Blazor:DetailedCircuitErrors=true (+ sunucu logları).
var detailedCircuitErrors = builder.Environment.IsDevelopment()
    || builder.Configuration.GetValue<bool>("Blazor:DetailedCircuitErrors");

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(o =>
    {
        o.DetailedErrors = detailedCircuitErrors;
        o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(5);
        o.DisconnectedCircuitMaxRetained = 100;
        o.JSInteropDefaultCallTimeout = TimeSpan.FromMinutes(2);
    });

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        ["application/javascript", "image/svg+xml"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);

// Caddy/Hostinger arkasında WebSocket + uzun dashboard yüklemeleri için SignalR süreleri
builder.Services.AddSignalR(hubOptions =>
{
    hubOptions.ClientTimeoutInterval = TimeSpan.FromSeconds(120);
    hubOptions.KeepAliveInterval = TimeSpan.FromSeconds(15);
    hubOptions.HandshakeTimeout = TimeSpan.FromSeconds(30);
    hubOptions.MaximumReceiveMessageSize = 256 * 1024;
});

// Add HttpClient for API calls with Polly retry policy
var apiBaseUrl = builder.Configuration["ApiSettings:BaseUrl"]
    ?? throw new InvalidOperationException("ApiSettings:BaseUrl configuration not found.");
// BaseAddress'in sonunda "/" olmamalı
if (apiBaseUrl.EndsWith("/"))
{
    apiBaseUrl = apiBaseUrl.TrimEnd('/');
}

// Docker prod: appsettings.json localhost/127.0.0.1 kalır; konteyner içinde API = api:8080
if (builder.Environment.IsProduction()
    && string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase)
    && Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var apiUri)
    && (apiUri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || apiUri.Host == "127.0.0.1"))
{
    apiBaseUrl = "http://api:8080";
}

// Polly retry policy for transient errors — 429 (rate limit) YENİDEN DENENMEZ;
// aksi halde tek tıklamada birden fazla login isteği gidip limit + çift uyarı oluşuyordu.
// Polly: yalnızca GET/HEAD, 1-2 retry + jitter. Mutation retry yok. 429 yeniden denenmez.
var retryPolicy = HttpPolicyExtensions
    .HandleTransientHttpError()
    .WaitAndRetryAsync(
        retryCount: 2,
        sleepDurationProvider: attempt =>
        {
            var backoffMs = (int)(Math.Pow(2, attempt) * 200);
            var jitterMs = Random.Shared.Next(50, 250);
            return TimeSpan.FromMilliseconds(backoffMs + jitterMs);
        },
        onRetry: (outcome, timespan, retryAttempt, context) =>
        {
            var logger = context.TryGetValue("logger", out var loggerObj)
                ? loggerObj as ILogger
                : null;
            logger?.LogWarning(
                "API request failed. Waiting {Timespan} before retry attempt {RetryAttempt}. Status: {StatusCode}",
                timespan, retryAttempt, outcome.Result?.StatusCode);
        });

var circuitBreakerPolicy = HttpPolicyExtensions
    .HandleTransientHttpError()
    .CircuitBreakerAsync(
        handledEventsAllowedBeforeBreaking: 8,
        durationOfBreak: TimeSpan.FromSeconds(30),
        onBreak: (_, _) => EstokDemo.Blazor.Telemetry.GlastokClientMetrics.RecordCircuitBreak(),
        onReset: () => { });

var retryAndCircuit = Policy.WrapAsync(circuitBreakerPolicy, retryPolicy);

IAsyncPolicy<HttpResponseMessage> SelectApiPolicy(HttpRequestMessage request)
{
    if (request.Method == HttpMethod.Get || request.Method == HttpMethod.Head)
        return retryAndCircuit;
    return circuitBreakerPolicy;
}

// RACE-FIX: AuthorizationMessageHandler resolves circuit-scoped services (the circuit's
// BffTokenService) via CircuitServicesAccessor instead of creating a fresh DI scope on
// every call. Without this, requests never saw the circuit's session.
builder.Services.AddScoped<EstokDemo.Blazor.Services.CircuitServicesAccessor>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    EstokDemo.Blazor.Services.ServicesAccessorCircuitHandler>();
builder.Services.AddScoped<CircuitHandler, CircuitDiagnosticsHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ClientIpForwardingHandler>();
builder.Services.AddTransient<AuthorizationMessageHandler>();

// Named HttpClient with retry policy and 401 handler.
// GÜV-13: çerez kabı kapalı — IHttpClientFactory işleyicileri kullanıcılar arasında paylaşır; API'nin
// giriş yanıtındaki çerezler (refresh token) başka kullanıcının isteğine eklenmesin.
builder.Services.AddHttpClient("ApiClient", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 5 * 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false })
.AddHttpMessageHandler<ClientIpForwardingHandler>()
.AddHttpMessageHandler<AuthorizationMessageHandler>()
.AddPolicyHandler(request => SelectApiPolicy(request));

builder.Services.AddHttpClient("DownloadProxy", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromMinutes(10);
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false });

// ApiService must be Scoped so all components in a Blazor circuit share
// the same instance (and its Authorization header set after login)
builder.Services.AddScoped<ApiService>(sp =>
{
    var factory = sp.GetRequiredService<IHttpClientFactory>();
    var client = factory.CreateClient("ApiClient");
    var logger = sp.GetService<ILogger<ApiService>>();
    return new ApiService(client, logger);
});

// Add Menu Service
builder.Services.AddScoped<EstokDemo.Blazor.Components.Layout.Services.IMenuService, EstokDemo.Blazor.Components.Layout.Services.MenuService>();

// Add Localization Service
builder.Services.AddScoped<EstokDemo.Shared.Services.LocalizationService>();

// Toast notification service (Phase 2A) - mounted by ToastHost in MainLayout.
builder.Services.AddScoped<EstokDemo.Blazor.Components.Shared.ToastService>();

// GÜV-13 (BFF): token'lar tarayıcıda değil, Blazor sunucusundaki oturumda (BffSessionStore).
// Tarayıcı yalnızca şifreli HttpOnly oturum çerezi taşır; çerez kimlik doğrulaması sayfaları ve
// indirmeleri HTTP seviyesinde korur (Pages/_Imports.razor [Authorize]); devrede kimlik durumu
// BffAuthenticationStateProvider'dan gelir (rol/izin claim'leri oturumdaki access token'dan).
builder.AddBff(apiBaseUrl);
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<RefreshStateService>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddSingleton<BusinessSettingsLoader>(); // ÜRN-04
builder.Services.AddSingleton(
    builder.Configuration.GetSection(FeatureFlags.SectionName).Get<FeatureFlags>() ?? new FeatureFlags());
builder.Services.AddScoped<HomeDashboardLoadCoordinator>();
builder.Services.AddScoped<CircuitAuthGate>();
builder.Services.AddScoped<CircuitBootstrap>();
builder.Services.AddScoped<UiErrorHelper>();

EstokDemo.Blazor.Telemetry.ObservabilityExtensions.AddObservability(builder);

var app = builder.Build();
app.Logger.LogInformation("Blazor API client BaseAddress: {ApiBaseUrl}", apiBaseUrl);

app.UseForwardedHeaders();

app.Use(async (context, next) =>
{
    context.Response.Headers["Permissions-Policy"] = "unload=*, camera=(), microphone=(), geolocation=(), payment=()";
    context.Response.OnStarting(() =>
    {
        if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
        {
            context.Response.GetTypedHeaders().CacheControl =
                new CacheControlHeaderValue { NoCache = true, MustRevalidate = true };
            // GÜV-13: CSP + güvenlik başlıkları (satır içi script yok).
            EstokDemo.Blazor.Security.SecurityHeaders.Apply(context);
        }

        return Task.CompletedTask;
    });
    await next();
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// TLS sonlandırma Caddy'de; konteyner içi trafik HTTP. Burada HTTPS redirect
// WebSocket/circuit sorunları ve "Failed to determine the https port" üretebilir.
// Resmi imajlar DOTNET_RUNNING_IN_CONTAINER=true set eder.
var runningInContainer = string.Equals(
    Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"),
    "true",
    StringComparison.OrdinalIgnoreCase);
if (!app.Environment.IsDevelopment() && !runningInContainer)
{
    app.UseHttpsRedirection();
}

app.Use(async (context, next) =>
{
    var hasDotfileSegment = context.Request.Path.Value?
        .Split('/', StringSplitOptions.RemoveEmptyEntries)
        .Any(segment => segment.StartsWith(".", StringComparison.Ordinal)) == true;
    if (hasDotfileSegment)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentLength = 0;
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return;
    }

    await next();
});

app.UseResponseCompression();

app.UseStaticFiles(new Microsoft.AspNetCore.Builder.StaticFileOptions
{
    ServeUnknownFileTypes = false,
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (ctx.File.Name.StartsWith("."))
        {
            ctx.Context.Response.StatusCode = StatusCodes.Status404NotFound;
            ctx.Context.Response.ContentLength = 0;
            ctx.Context.Response.Body = System.IO.Stream.Null;
            return;
        }
        ctx.Context.Response.Headers["Vary"] = "Accept-Encoding";

        var path = ctx.Context.Request.Path;
        var version = ctx.Context.Request.Query["v"].ToString();
        var explicitlyVersioned = Regex.IsMatch(
            version,
            "^[A-Za-z0-9][A-Za-z0-9._-]{5,64}$",
            RegexOptions.CultureInvariant);

        if (explicitlyVersioned && !path.StartsWithSegments("/_framework"))
        {
            ctx.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
        }
        else
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache,must-revalidate";
        }
    }
});
// GÜV-13: oturum çerezi. Statik dosyalardan sonra (varlık istekleri oturum doğrulamasına girmez),
// antiforgery'den önce. Oturumsuz sayfa isteği /login?returnUrl=… adresine yönlenir.
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok("healthy"));
EstokDemo.Blazor.Telemetry.ObservabilityExtensions.MapMetricsEndpoint(app);
app.MapBffEndpoints();

// GÜV-13: indirmeler oturum çereziyle yetkilendirilir; API'ye sunucu tarafı oturumun token'ı gider.
app.MapGet("/downloads/product-import-template", async (
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    BffTokenService tokens) =>
{
    await ProxyAuthorizedDownloadAsync(
        context,
        httpClientFactory,
        tokens,
        "/api/product-import/template");
}).RequireAuthorization();

app.MapGet("/downloads/stock-report", async (
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    BffTokenService tokens) =>
{
    await ProxyAuthorizedDownloadAsync(
        context,
        httpClientFactory,
        tokens,
        "/api/reports/stock-levels/export" + context.Request.QueryString);
}).RequireAuthorization();

app.MapGet("/downloads/invoices/{id:int}/pdf", async (
    int id,
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    BffTokenService tokens) =>
{
    await ProxyAuthorizedDownloadAsync(
        context,
        httpClientFactory,
        tokens,
        $"/api/invoices/{id}/pdf");
}).RequireAuthorization();

app.MapGet("/downloads/customers/{id:int}/personal-data", async (
    int id,
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    BffTokenService tokens) =>
{
    // GÜV-17 (KVKK md. 11): müşterinin kişisel verileri (JSON).
    await ProxyAuthorizedDownloadAsync(
        context,
        httpClientFactory,
        tokens,
        $"/api/customers/{id}/personal-data");
}).RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

static async Task ProxyAuthorizedDownloadAsync(
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    BffTokenService tokens,
    string upstreamPath)
{
    tokens.Attach(context.User);
    var accessToken = await tokens.GetAccessTokenAsync(context.RequestAborted);
    if (string.IsNullOrEmpty(accessToken))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var client = httpClientFactory.CreateClient("DownloadProxy");
    var upstream = await SendDownloadAsync(client, upstreamPath, accessToken, context.RequestAborted);
    // Token API'de geçersiz sayıldıysa (ör. anahtar değişti) bir kez yenilenip tekrar denenir.
    if (upstream.StatusCode == System.Net.HttpStatusCode.Unauthorized
        && await tokens.RefreshAsync(accessToken, context.RequestAborted) == TokenRefreshOutcome.Success
        && tokens.Current?.AccessToken is { Length: > 0 } renewed)
    {
        upstream.Dispose();
        upstream = await SendDownloadAsync(client, upstreamPath, renewed, context.RequestAborted);
    }

    using var _ = upstream;
    context.Response.StatusCode = (int)upstream.StatusCode;
    context.Response.ContentType = upstream.Content.Headers.ContentType?.ToString();
    if (upstream.Content.Headers.ContentDisposition is { } disposition)
        context.Response.Headers.ContentDisposition = disposition.ToString();
    if (!upstream.IsSuccessStatusCode)
        return;

    await upstream.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
}

static async Task<HttpResponseMessage> SendDownloadAsync(
    HttpClient client,
    string upstreamPath,
    string accessToken,
    CancellationToken cancellationToken)
{
    using var request = new HttpRequestMessage(HttpMethod.Get, upstreamPath);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
}

app.Run();

public partial class BlazorProgramMarker
{
}
