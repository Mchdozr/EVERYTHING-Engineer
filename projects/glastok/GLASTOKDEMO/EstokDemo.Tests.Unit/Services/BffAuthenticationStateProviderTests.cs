using System.Security.Claims;
using EstokDemo.Blazor.Services.Bff;
using EstokDemo.Tests.Unit.Common;
using Microsoft.AspNetCore.Components.Authorization;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// GÜV-13: devrenin kimlik durumu çerezdeki oturum kimliğinden ve oturumdaki access token'dan gelir;
/// JS interop / tarayıcı depolaması kullanılmaz.
/// </summary>
public sealed class BffAuthenticationStateProviderTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly FakeBffAuthApi _api = new();

    public void Dispose() => _directory.Dispose();

    private (BffAuthenticationStateProvider Provider, BffSessionStore Store, string SessionId) SignedIn(string role = "Admin")
    {
        var store = BffTestData.Store(_directory.Path);
        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt(role)));
        var provider = new BffAuthenticationStateProvider(BffTestData.Tokens(store, _api, sessionId: null));
        provider.SetAuthenticationState(Task.FromResult(new AuthenticationState(BffTestData.CookiePrincipal(session.Id))));
        return (provider, store, session.Id);
    }

    [Fact]
    public async Task Cookie_session_maps_to_claims_from_the_sessions_access_token()
    {
        var (provider, _, _) = SignedIn(role: "Sales");

        var state = await provider.GetAuthenticationStateAsync();

        Assert.True(state.User.Identity?.IsAuthenticated);
        Assert.Equal("admin", state.User.Identity?.Name);
        Assert.True(state.User.IsInRole("Sales"));
        Assert.False(state.User.IsInRole("Admin"));
        Assert.Equal("1", state.User.FindFirst(ClaimTypes.NameIdentifier)?.Value);
    }

    [Fact]
    public async Task Cookie_without_session_claim_is_anonymous()
    {
        var store = BffTestData.Store(_directory.Path);
        var provider = new BffAuthenticationStateProvider(BffTestData.Tokens(store, _api, sessionId: null));

        provider.SetAuthenticationState(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))));
        var state = await provider.GetAuthenticationStateAsync();

        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task Session_closed_elsewhere_turns_anonymous_and_notifies_once()
    {
        var (provider, store, sessionId) = SignedIn();
        Assert.True((await provider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
        var notifications = new List<AuthenticationState>();
        provider.AuthenticationStateChanged += task => notifications.Add(task.Result);

        store.Remove(sessionId);
        var first = await provider.GetAuthenticationStateAsync();
        var second = await provider.GetAuthenticationStateAsync();

        Assert.False(first.User.Identity?.IsAuthenticated);
        Assert.False(second.User.Identity?.IsAuthenticated);
        var notified = Assert.Single(notifications);
        Assert.False(notified.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task Refreshed_token_updates_roles_without_new_login()
    {
        var (provider, store, sessionId) = SignedIn(role: "Sales");
        Assert.True((await provider.GetAuthenticationStateAsync()).User.IsInRole("Sales"));

        var session = store.Get(sessionId)!;
        store.Update(session, BffSessionStore.ToData(
            BffTestData.Login(BffTestData.FreshJwt("Admin"), "refresh-2", "Admin"), session.Data, DateTime.UtcNow));

        var state = await provider.GetAuthenticationStateAsync();
        Assert.True(state.User.IsInRole("Admin"));
        Assert.False(state.User.IsInRole("Sales"));
    }
}
