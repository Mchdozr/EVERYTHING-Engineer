using EstokDemo.Blazor.Services;
using EstokDemo.Tests.Unit.Common;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// GÜV-13: sunucu tarafı oturumun token yenilemesi ve çıkışı. API refresh token'ı her yenilemede
/// döndürür ve eskisinin tekrar kullanımında kullanıcının tüm oturumlarını kapatır; bu yüzden aynı
/// oturumu paylaşan sekmeler (devreler) aynı anda yenilese de API'ye tek istek gitmelidir.
/// </summary>
public sealed class BffTokenServiceTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly FakeBffAuthApi _api = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Fresh_token_is_returned_without_refresh()
    {
        var store = BffTestData.Store(_directory.Path);
        var token = BffTestData.FreshJwt();
        var session = store.Create(BffTestData.Login(token));

        var result = await BffTestData.Tokens(store, _api, session.Id).GetAccessTokenAsync();

        Assert.Equal(token, result);
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task Token_about_to_expire_is_refreshed_before_use_and_refresh_token_rotates()
    {
        var store = BffTestData.Store(_directory.Path);
        var expiring = BffTestData.Jwt(DateTime.UtcNow.AddSeconds(20));
        var session = store.Create(BffTestData.Login(expiring, "refresh-1"));

        var result = await BffTestData.Tokens(store, _api, session.Id).GetAccessTokenAsync();

        Assert.NotEqual(expiring, result);
        Assert.Equal(1, _api.RefreshCalls);
        Assert.Equal("refresh-1", Assert.Single(_api.RefreshTokensSeen));
        Assert.Equal("refresh-1+", store.Get(session.Id)!.Data.RefreshToken);
        Assert.Equal(result, store.Get(session.Id)!.Data.AccessToken);
    }

    [Fact]
    public async Task Two_tabs_refreshing_the_same_session_call_the_api_once()
    {
        var store = BffTestData.Store(_directory.Path);
        var stale = BffTestData.Jwt(DateTime.UtcNow.AddSeconds(5));
        var session = store.Create(BffTestData.Login(stale, "refresh-1"));
        _api.RefreshDelay = TimeSpan.FromMilliseconds(150);
        var tabA = BffTestData.Tokens(store, _api, session.Id);
        var tabB = BffTestData.Tokens(store, _api, session.Id);

        var outcomes = await Task.WhenAll(tabA.RefreshAsync(stale), tabB.RefreshAsync(stale), tabA.RefreshAsync(stale));

        Assert.All(outcomes, outcome => Assert.Equal(TokenRefreshOutcome.Success, outcome));
        Assert.Equal(1, _api.RefreshCalls);
        Assert.Equal(tabA.Current!.AccessToken, tabB.Current!.AccessToken);
    }

    [Fact]
    public async Task Rejected_refresh_removes_the_session()
    {
        var store = BffTestData.Store(_directory.Path);
        var token = BffTestData.FreshJwt();
        var session = store.Create(BffTestData.Login(token));
        _api.OnRefresh = _ => (null, true);
        var tokens = BffTestData.Tokens(store, _api, session.Id);

        var outcome = await tokens.RefreshAsync(token);

        Assert.Equal(TokenRefreshOutcome.FailedSessionRejected, outcome);
        Assert.Null(store.Get(session.Id));
        Assert.Null(await tokens.GetAccessTokenAsync());
    }

    [Fact]
    public async Task Transient_refresh_failure_keeps_the_session()
    {
        var store = BffTestData.Store(_directory.Path);
        var token = BffTestData.FreshJwt();
        var session = store.Create(BffTestData.Login(token));
        _api.OnRefresh = _ => (null, false);

        var outcome = await BffTestData.Tokens(store, _api, session.Id).RefreshAsync(token);

        Assert.Equal(TokenRefreshOutcome.FailedTransient, outcome);
        Assert.Equal(token, store.Get(session.Id)!.Data.AccessToken);
    }

    [Fact]
    public async Task Without_session_there_is_no_token_and_no_api_call()
    {
        var store = BffTestData.Store(_directory.Path);

        var tokens = BffTestData.Tokens(store, _api, sessionId: null);

        Assert.Null(await tokens.GetAccessTokenAsync());
        Assert.Equal(TokenRefreshOutcome.FailedNoRefreshToken, await tokens.RefreshAsync("x"));
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task Sign_out_revokes_this_sessions_refresh_token_and_removes_session()
    {
        var store = BffTestData.Store(_directory.Path);
        var token = BffTestData.FreshJwt();
        var session = store.Create(BffTestData.Login(token, "refresh-1"));

        await BffTestData.Tokens(store, _api, session.Id).SignOutAsync();

        Assert.Equal((token, "refresh-1"), Assert.Single(_api.Logouts));
        Assert.Null(store.Get(session.Id));
        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task Sign_out_with_expired_access_token_refreshes_first()
    {
        // API'nin çıkış ucu geçerli access token ister; süresi dolmuşsa önce yenilenir.
        var store = BffTestData.Store(_directory.Path);
        var session = store.Create(BffTestData.Login(BffTestData.Jwt(DateTime.UtcNow.AddMinutes(-5)), "refresh-1"));

        await BffTestData.Tokens(store, _api, session.Id).SignOutAsync();

        Assert.Equal(1, _api.RefreshCalls);
        var logout = Assert.Single(_api.Logouts);
        Assert.Equal("refresh-1+", logout.RefreshToken);
        Assert.Null(store.Get(session.Id));
    }
}
