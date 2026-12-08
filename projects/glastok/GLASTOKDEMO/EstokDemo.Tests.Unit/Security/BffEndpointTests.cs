using System.Net;
using System.Net.Http.Json;
using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Tests.Unit.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// GÜV-13 (BFF) uçtan uca HTTP davranışı: sayfalar oturum çereziyle korunur, çerez tek kullanımlık
/// biletle alınır, HttpOnly'dir ve token içermez; indirmeler API'ye oturumun token'ıyla gider.
/// </summary>
public sealed class BffEndpointTests : IDisposable
{
    private readonly BffFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private HttpClient Browser() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    private BffSessionStore Store => _factory.Services.GetRequiredService<BffSessionStore>();

    private static HttpRequestMessage CompleteLogin(string? ticket, bool withHeader = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/bff/complete-login")
        {
            Content = JsonContent.Create(new { ticket })
        };
        if (withHeader)
            request.Headers.Add(BffSetup.RequestHeader, "1");
        return request;
    }

    private async Task<(HttpClient Browser, BffSession Session, HttpResponseMessage Login)> SignedInAsync(bool persistent = false)
    {
        var session = Store.Create(BffTestData.Login(BffTestData.FreshJwt(), "refresh-1"));
        var browser = Browser();
        var login = await browser.SendAsync(CompleteLogin(Store.IssueTicket(session.Id, persistent)));
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        return (browser, session, login);
    }

    private static string SessionCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("glastok.session=", StringComparison.Ordinal));

    [Fact]
    public async Task Anonymous_page_request_redirects_to_login_with_return_url_before_blazor_starts()
    {
        using var response = await Browser().GetAsync("/products?page=2");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?returnUrl=%2Fproducts%3Fpage%3D2", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/forgot-password")]
    [InlineData("/not-found")]
    public async Task Public_pages_stay_reachable_without_session(string path)
    {
        using var response = await Browser().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_download_gets_401_instead_of_login_html()
    {
        using var response = await Browser().GetAsync("/downloads/stock-report");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Ticket_sets_httponly_lax_session_cookie_without_tokens_and_opens_pages()
    {
        var (browser, session, login) = await SignedInAsync();

        var cookie = SessionCookie(login).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.DoesNotContain("expires=", cookie); // "Beni hatırla" yok: tarayıcı oturumu çerezi
        Assert.DoesNotContain(session.Data.AccessToken.ToLowerInvariant(), cookie);
        Assert.DoesNotContain("refresh-1", cookie);

        using var page = await browser.GetAsync("/products");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("<body data-enhance-nav=\"false\">", await page.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Remember_me_makes_the_cookie_persistent()
    {
        var (_, _, login) = await SignedInAsync(persistent: true);

        Assert.Contains("expires=", SessionCookie(login).ToLowerInvariant());
    }

    [Fact]
    public async Task Ticket_cannot_be_reused_or_guessed()
    {
        var session = Store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        var ticket = Store.IssueTicket(session.Id, persistent: false);

        using var first = await Browser().SendAsync(CompleteLogin(ticket));
        using var second = await Browser().SendAsync(CompleteLogin(ticket));
        using var guessed = await Browser().SendAsync(CompleteLogin("tahmin"));

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, guessed.StatusCode);
    }

    [Fact]
    public async Task Session_endpoints_reject_cross_site_calls()
    {
        var session = Store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        var ticket = Store.IssueTicket(session.Id, persistent: false);

        using var withoutHeader = await Browser().SendAsync(CompleteLogin(ticket, withHeader: false));
        var crossSite = CompleteLogin(ticket);
        crossSite.Headers.Add("Sec-Fetch-Site", "cross-site");
        using var crossSiteResponse = await Browser().SendAsync(crossSite);

        Assert.Equal(HttpStatusCode.BadRequest, withoutHeader.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, crossSiteResponse.StatusCode);
        // Reddedilen istekler bileti tüketmez.
        using var sameOrigin = await Browser().SendAsync(CompleteLogin(ticket));
        Assert.Equal(HttpStatusCode.NoContent, sameOrigin.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token_removes_session_and_clears_cookie()
    {
        var (browser, session, _) = await SignedInAsync();
        var logout = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        logout.Headers.Add(BffSetup.RequestHeader, "1");

        using var response = await browser.SendAsync(logout);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=thu, 01 jan 1970", SessionCookie(response).ToLowerInvariant());
        Assert.Null(Store.Get(session.Id));
        Assert.Equal("refresh-1", Assert.Single(_factory.Api.Logouts).RefreshToken);

        using var page = await browser.GetAsync("/products");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    [Fact]
    public async Task Cookie_of_a_session_closed_elsewhere_is_rejected_and_deleted()
    {
        var (browser, session, _) = await SignedInAsync();
        Store.Remove(session.Id);

        using var page = await browser.GetAsync("/products");

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/login", page.Headers.Location?.OriginalString);
        Assert.Contains("expires=thu, 01 jan 1970", SessionCookie(page).ToLowerInvariant());
    }

    [Fact]
    public async Task Download_is_proxied_with_the_sessions_token_not_a_browser_header()
    {
        var (browser, session, _) = await SignedInAsync();

        using var response = await browser.GetAsync("/downloads/stock-report?warehouseId=3");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("kod;miktar", await response.Content.ReadAsStringAsync());
        var upstream = Assert.Single(_factory.Upstream.Requests);
        Assert.Equal("/api/reports/stock-levels/export?warehouseId=3", upstream.PathAndQuery);
        Assert.Equal(session.Data.AccessToken, upstream.Token);
    }

    [Fact]
    public async Task Download_retries_once_with_refreshed_token_when_api_rejects_it()
    {
        var (browser, session, _) = await SignedInAsync();
        var rejected = session.Data.AccessToken;
        _factory.Upstream.Reject = token => token == rejected;

        using var response = await browser.GetAsync("/downloads/invoices/7/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _factory.Api.RefreshCalls);
        Assert.Equal(2, _factory.Upstream.Requests.Count);
        Assert.Equal(Store.Get(session.Id)!.Data.AccessToken, _factory.Upstream.Requests[1].Token);
    }

    private sealed class BffFactory : WebApplicationFactory<BlazorProgramMarker>
    {
        private readonly TempDirectory _sessions = new();

        public FakeBffAuthApi Api { get; } = new();
        public RecordingUpstream Upstream { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ApiSettings:BaseUrl"] = "http://localhost:5015",
                    ["Bff:SessionDirectory"] = _sessions.Path
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<BffAuthApiClient>(Api);
                services.AddHttpClient("DownloadProxy")
                    .ConfigurePrimaryHttpMessageHandler(() => new RecordingUpstreamHandler(Upstream));
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                _sessions.Dispose();
        }
    }

    private sealed class RecordingUpstream
    {
        public List<(string PathAndQuery, string? Token)> Requests { get; } = new();
        public Func<string?, bool> Reject { get; set; } = _ => false;
    }

    private sealed class RecordingUpstreamHandler(RecordingUpstream upstream) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var token = request.Headers.Authorization?.Parameter;
            lock (upstream.Requests)
                upstream.Requests.Add((request.RequestUri!.PathAndQuery, token));
            return Task.FromResult(upstream.Reject(token)
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("kod;miktar") });
        }
    }
}
