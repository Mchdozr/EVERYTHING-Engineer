using EstokDemo.Tests.Unit.Common;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// GÜV-13: sunucu tarafı oturum deposu. Token'lar tarayıcı yerine burada; Blazor yeniden başlayınca
/// oturum düşmesin diye şifreli dosyaya yazılır.
/// </summary>
public sealed class BffSessionStoreTests : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Session_survives_restart_through_encrypted_file()
    {
        var protection = new EphemeralDataProtectionProvider();
        var token = BffTestData.FreshJwt();
        var session = BffTestData.Store(_directory.Path, protection).Create(BffTestData.Login(token, "refresh-secret-123"));

        // Yeni süreç: aynı anahtar halkası, bellek boş.
        var restored = BffTestData.Store(_directory.Path, protection).Get(session.Id);

        Assert.NotNull(restored);
        Assert.Equal(token, restored.Data.AccessToken);
        Assert.Equal("refresh-secret-123", restored.Data.RefreshToken);
        Assert.Equal("admin", restored.Data.User?.Username);

        // Dosya adı oturum kimliğini, içerik token'ları açık metin olarak içermez.
        var file = Assert.Single(Directory.GetFiles(_directory.Path, "*.session"));
        Assert.DoesNotContain(session.Id, Path.GetFileName(file));
        var content = File.ReadAllText(file);
        Assert.DoesNotContain("refresh-secret-123", content);
        Assert.DoesNotContain(token, content);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
    }

    [Fact]
    public void Token_lifetime_is_known_for_proactive_refresh_threshold()
    {
        // SessionExpiryWarning eşiği ömrün yarısını geçmez (kısa ömürlü token'da yenileme fırtınası olmasın).
        var store = BffTestData.Store(_directory.Path);
        var session = store.Create(BffTestData.Login(BffTestData.Jwt(DateTime.UtcNow.AddMinutes(3))));

        Assert.NotNull(session.Data.AccessTokenLifetime);
        Assert.InRange(session.Data.AccessTokenLifetime.Value.TotalSeconds, 170, 181);
    }

    [Fact]
    public void Session_file_from_another_key_ring_is_ignored()
    {
        var session = BffTestData.Store(_directory.Path).Create(BffTestData.Login(BffTestData.FreshJwt()));

        var otherKeys = BffTestData.Store(_directory.Path, new EphemeralDataProtectionProvider());

        Assert.Null(otherKeys.Get(session.Id));
    }

    [Fact]
    public void Ticket_is_single_use_and_carries_remember_me()
    {
        var store = BffTestData.Store(_directory.Path);
        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        var ticket = store.IssueTicket(session.Id, persistent: true);

        var redeemed = store.RedeemTicket(ticket);

        Assert.NotNull(redeemed);
        Assert.Same(session, redeemed.Session);
        Assert.True(redeemed.Persistent);
        Assert.Null(store.RedeemTicket(ticket));
        Assert.Null(store.RedeemTicket("uydurma-bilet"));
        Assert.Null(store.RedeemTicket(null));
    }

    [Fact]
    public void Ticket_for_removed_session_is_rejected()
    {
        var store = BffTestData.Store(_directory.Path);
        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        var ticket = store.IssueTicket(session.Id, persistent: false);

        store.Remove(session.Id);

        Assert.Null(store.RedeemTicket(ticket));
    }

    [Fact]
    public async Task Idle_session_expires_and_its_file_is_deleted()
    {
        var store = BffTestData.Store(_directory.Path, idleTimeout: TimeSpan.FromMilliseconds(200));
        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt()));
        Assert.Single(Directory.GetFiles(_directory.Path, "*.session"));

        await Task.Delay(400);

        Assert.Null(store.Get(session.Id));
        Assert.Empty(Directory.GetFiles(_directory.Path, "*.session"));
    }

    [Fact]
    public void Remove_deletes_memory_and_file()
    {
        var protection = new EphemeralDataProtectionProvider();
        var store = BffTestData.Store(_directory.Path, protection);
        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt()));

        store.Remove(session.Id);

        Assert.Null(store.Get(session.Id));
        Assert.Null(BffTestData.Store(_directory.Path, protection).Get(session.Id));
    }

    [Fact]
    public void Session_ids_are_unguessable_and_unique()
    {
        var store = BffTestData.Store(_directory.Path);
        var ids = Enumerable.Range(0, 20)
            .Select(_ => store.Create(BffTestData.Login(BffTestData.FreshJwt())).Id)
            .ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.True(id.Length >= 43, "256 bit rastgele kimlik beklenir"));
    }

    [Fact]
    public void Unwritable_directory_falls_back_to_memory()
    {
        // Klasör yerine dosya: oluşturulamaz → yalnızca bellek (uygulama çalışmaya devam eder).
        Directory.CreateDirectory(_directory.Path);
        var blocker = Path.Combine(_directory.Path, "not-a-directory");
        File.WriteAllText(blocker, "x");
        var store = BffTestData.Store(blocker);

        var session = store.Create(BffTestData.Login(BffTestData.FreshJwt()));

        Assert.False(store.IsPersistent);
        Assert.NotNull(store.Get(session.Id));
    }
}
