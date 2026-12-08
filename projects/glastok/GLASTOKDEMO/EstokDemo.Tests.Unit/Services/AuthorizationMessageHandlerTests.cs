using System.Net;
using EstokDemo.Blazor.Services;
using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Tests.Unit.Common;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// GÜV-13: istek işleyicisi token'ı devrenin sunucu tarafı oturumundan ekler (JS interop yok); 401'de
/// oturumun token'ını yenileyip isteği bir kez tekrarlar.
/// </summary>
public sealed class AuthorizationMessageHandlerTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly FakeBffAuthApi _api = new();
    private readonly BffSessionStore _store;

    public AuthorizationMessageHandlerTests()
    {
        _store = BffTestData.Store(_directory.Path);
    }

    public void Dispose() => _directory.Dispose();

    /// <summary>API taklidi: yalnızca <see cref="ValidToken"/> ile 200, diğer durumlarda 401.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        public Func<string?, bool> IsValid { get; set; } = _ => true;
        public List<string?> AuthorizationHeaders { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var token = request.Headers.Authorization?.Parameter;
            lock (AuthorizationHeaders)
                AuthorizationHeaders.Add(token);
            return Task.FromResult(new HttpResponseMessage(IsValid(token) ? HttpStatusCode.OK : HttpStatusCode.Unauthorized));
        }
    }

    private (HttpClient Client, FakeApi Api, IServiceScope Circuit) CreateCircuitClient(string? sessionId)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(_store)
            .AddSingleton<BffAuthApiClient>(_api)
            .AddScoped<BffTokenService>()
            .AddScoped<BffAuthenticationStateProvider>()
            .AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<BffAuthenticationStateProvider>())
            .BuildServiceProvider();
        var circuit = services.CreateScope();
        if (sessionId != null)
            circuit.ServiceProvider.GetRequiredService<BffTokenService>().Attach(BffTestData.CookiePrincipal(sessionId));

        // Devre etkinliği: işleyici devrenin servislerini CircuitServicesAccessor'dan çözer.
        var accessor = new CircuitServicesAccessor { Services = circuit.ServiceProvider };
        var api = new FakeApi();
        var handler = new AuthorizationMessageHandler(services, accessor) { InnerHandler = api };
        return (new HttpClient(handler) { BaseAddress = new Uri("http://api:8080") }, api, circuit);
    }

    [Fact]
    public async Task Request_carries_the_sessions_access_token()
    {
        var token = BffTestData.FreshJwt();
        var session = _store.Create(BffTestData.Login(token));
        var (client, api, circuit) = CreateCircuitClient(session.Id);
        using var _ = circuit;

        var response = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(token, Assert.Single(api.AuthorizationHeaders));
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task LoginUnauthorized_ShouldNotRefreshOrLogout()
    {
        // UI-03: yanlış şifre 401'i refresh/çıkış akışına girince Login formu sıfırlanıp mesaj kayboluyordu.
        var session = _store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        var (client, api, circuit) = CreateCircuitClient(session.Id);
        using var _ = circuit;
        api.IsValid = _ => false;

        var response = await client.PostAsync("/api/auth/login", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(Assert.Single(api.AuthorizationHeaders));
        Assert.Equal(0, _api.RefreshCalls);
        Assert.NotNull(_store.Get(session.Id));
    }

    [Fact]
    public async Task Unauthorized_response_refreshes_once_and_retries_with_new_token()
    {
        var rejected = BffTestData.FreshJwt();
        var session = _store.Create(BffTestData.Login(rejected));
        var (client, api, circuit) = CreateCircuitClient(session.Id);
        using var _ = circuit;
        api.IsValid = token => token != rejected;

        var response = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _api.RefreshCalls);
        Assert.Equal(2, api.AuthorizationHeaders.Count);
        Assert.Equal(rejected, api.AuthorizationHeaders[0]);
        Assert.Equal(_store.Get(session.Id)!.Data.AccessToken, api.AuthorizationHeaders[1]);
    }

    [Fact]
    public async Task Parallel_unauthorized_requests_share_a_single_refresh()
    {
        var rejected = BffTestData.FreshJwt();
        var session = _store.Create(BffTestData.Login(rejected));
        var (client, api, circuit) = CreateCircuitClient(session.Id);
        using var _ = circuit;
        api.IsValid = token => token != rejected;
        _api.RefreshDelay = TimeSpan.FromMilliseconds(100);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.GetAsync("/api/products")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, _api.RefreshCalls);
    }

    [Fact]
    public async Task Rejected_refresh_returns_401_and_ends_the_session()
    {
        var token = BffTestData.FreshJwt();
        var session = _store.Create(BffTestData.Login(token));
        var (client, api, circuit) = CreateCircuitClient(session.Id);
        using var _ = circuit;
        api.IsValid = _ => false;
        _api.OnRefresh = _ => (null, true);

        var response = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(_store.Get(session.Id));
        Assert.Single(api.AuthorizationHeaders);
    }

    [Fact]
    public async Task Without_session_request_goes_out_without_token_and_no_refresh()
    {
        var (client, api, circuit) = CreateCircuitClient(sessionId: null);
        using var _ = circuit;
        api.IsValid = token => token != null;

        var response = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(Assert.Single(api.AuthorizationHeaders));
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Theory]
    [InlineData("http://api:8080/api/auth/login", true)]
    [InlineData("http://api:8080/API/Auth/Login", true)]
    [InlineData("http://api:8080/api/auth/refresh", false)]
    [InlineData("http://api:8080/api/products", false)]
    public void IsLoginRequest_MatchesOnlyLoginEndpoint(string url, bool expected)
    {
        Assert.Equal(expected, AuthorizationMessageHandler.IsLoginRequest(
            new HttpRequestMessage(HttpMethod.Post, url)));
    }
}
