using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace EstokDemo.Blazor.Services.Bff;

/// <summary>GÜV-13 (BFF) yapılandırması.</summary>
public sealed class BffOptions
{
    public const string SectionName = "Bff";

    /// <summary>Oturum çerezinin adı (yalnızca oturum kimliği taşır; token'lar sunucuda).</summary>
    public string CookieName { get; set; } = "glastok.session";

    /// <summary>Hareketsiz kalan oturum bu süre sonra sona erer.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromHours(8);

    /// <summary>
    /// Çerez yalnızca HTTPS'te gönderilsin mi (Secure). Boşsa Development dışında her zaman (TLS ters
    /// vekilde sonlansa ve X-Forwarded-Proto gelmese de); Development'ta isteğin şemasına göre.
    /// </summary>
    public bool? SecureCookie { get; set; }

    /// <summary>
    /// Oturumların şifreli olarak yazıldığı klasör (Blazor yeniden başlayınca oturum düşmesin). Boşsa
    /// ~/.aspnet/glastok-sessions; yazılamıyorsa yalnızca bellek kullanılır.
    /// </summary>
    public string? SessionDirectory { get; set; }
}

/// <summary>Sunucu tarafı oturum: access/refresh token ve giriş yanıtındaki kullanıcı bilgisi.</summary>
public sealed record BffSessionData(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresUtc,
    UserInfo? User,
    DateTime CreatedUtc,
    DateTime AccessTokenIssuedUtc = default)
{
    /// <summary>Access token ömrü (bilinmiyorsa null).</summary>
    public TimeSpan? AccessTokenLifetime =>
        AccessTokenIssuedUtc == default ? null : AccessTokenExpiresUtc - AccessTokenIssuedUtc;
}

public sealed class BffSession
{
    internal BffSession(string id, BffSessionData data, DateTime lastActivityUtc)
    {
        Id = id;
        Data = data;
        LastActivityUtc = lastActivityUtc;
    }

    public string Id { get; }
    public BffSessionData Data { get; internal set; }
    public DateTime LastActivityUtc { get; internal set; }

    /// <summary>Aynı oturumun eşzamanlı yenilemeleri sıraya girer (API refresh token'ı döndürür).</summary>
    internal SemaphoreSlim RefreshLock { get; } = new(1, 1);
}

/// <summary>
/// GÜV-13: token'lar tarayıcıdan kaldırıldı; burada (Blazor sunucusunda) tutulur. Tarayıcıdaki HttpOnly
/// çerez yalnızca oturum kimliğini taşır. Oturumlar DataProtection ile şifrelenip diske yazılır; böylece
/// Blazor yeniden başlayınca kullanıcılar çıkış yapmaz. Refresh token bilinçli olarak çerezde DEĞİL: API
/// her yenilemede token'ı döndürür ve eski token'ın tekrar kullanımında kullanıcının TÜM oturumlarını
/// iptal eder; devre içinde yenilenen token'ın eski kopyası çerezde kalırsa bu tetiklenirdi.
/// </summary>
public sealed class BffSessionStore
{
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ActivityPersistInterval = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, BffSession> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, TicketEntry> _tickets = new(StringComparer.Ordinal);
    private readonly IDataProtector _protector;
    private readonly ILogger<BffSessionStore> _logger;
    private readonly TimeSpan _idleTimeout;
    private readonly string? _directory;

    public BffSessionStore(IDataProtectionProvider dataProtection, IOptions<BffOptions> options, ILogger<BffSessionStore> logger)
    {
        _protector = dataProtection.CreateProtector("Glastok.Bff.Sessions.v1");
        _logger = logger;
        _idleTimeout = options.Value.IdleTimeout;
        _directory = PrepareDirectory(options.Value.SessionDirectory);
    }

    public bool IsPersistent => _directory != null;

    public BffSession Create(LoginResponse login)
    {
        PurgeExpired();
        var now = DateTime.UtcNow;
        var session = new BffSession(NewSecret(), ToData(login, previous: null, now), now);
        _sessions[session.Id] = session;
        Persist(session);
        return session;
    }

    public static BffSessionData ToData(LoginResponse response, BffSessionData? previous, DateTime now) => new(
        response.Token,
        string.IsNullOrEmpty(response.RefreshToken) ? previous?.RefreshToken ?? string.Empty : response.RefreshToken,
        JwtClaimsParser.GetExpiryUtc(JwtClaimsParser.Parse(response.Token)) ?? now.AddMinutes(5),
        response.User is { Id: > 0 } ? response.User : previous?.User,
        previous?.CreatedUtc ?? now,
        now);

    /// <summary>
    /// Girişten sonra devrenin tarayıcıya verdiği tek kullanımlık bilet; tarayıcı çerezi bununla alır
    /// (<c>/bff/complete-login</c>). <paramref name="persistent"/>: "Beni hatırla" — çerez tarayıcı
    /// kapanınca silinmez.
    /// </summary>
    public string IssueTicket(string sessionId, bool persistent)
    {
        var ticket = NewSecret();
        _tickets[ticket] = new TicketEntry(sessionId, persistent, DateTime.UtcNow.Add(TicketLifetime));
        return ticket;
    }

    public BffLoginTicket? RedeemTicket(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket) || !_tickets.TryRemove(ticket, out var entry) || entry.ExpiresUtc < DateTime.UtcNow)
            return null;
        var session = Get(entry.SessionId);
        return session == null ? null : new BffLoginTicket(session, entry.Persistent);
    }

    /// <summary>Oturum (bellek, yoksa disk); hareketsizlik süresi dolduysa silinir ve null döner.</summary>
    public BffSession? Get(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return null;

        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            session = Load(sessionId);
            if (session == null)
                return null;
            session = _sessions.GetOrAdd(sessionId, session);
        }

        var now = DateTime.UtcNow;
        if (now - session.LastActivityUtc > _idleTimeout)
        {
            Remove(sessionId);
            return null;
        }

        var persistActivity = now - session.LastActivityUtc > ActivityPersistInterval;
        session.LastActivityUtc = now;
        if (persistActivity)
            Persist(session);
        return session;
    }

    public void Update(BffSession session, BffSessionData data)
    {
        session.Data = data;
        session.LastActivityUtc = DateTime.UtcNow;
        Persist(session);
    }

    public void Remove(string sessionId)
    {
        _sessions.TryRemove(sessionId, out _);
        if (_directory == null)
            return;
        try
        {
            File.Delete(PathFor(sessionId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Oturum dosyası silinemedi");
        }
    }

    public void PurgeExpired()
    {
        var now = DateTime.UtcNow;
        foreach (var (ticket, entry) in _tickets)
        {
            if (entry.ExpiresUtc < now)
                _tickets.TryRemove(ticket, out _);
        }

        foreach (var (id, session) in _sessions)
        {
            if (now - session.LastActivityUtc > _idleTimeout)
                Remove(id);
        }

        if (_directory == null)
            return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(_directory, "*.session"))
            {
                if (now - File.GetLastWriteTimeUtc(file) > _idleTimeout + ActivityPersistInterval)
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Süresi dolan oturum dosyaları temizlenemedi");
        }
    }

    private void Persist(BffSession session)
    {
        if (_directory == null)
            return;
        try
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(new StoredSession(session.Id, session.Data, session.LastActivityUtc), Json);
            var path = PathFor(session.Id);
            var temp = path + ".tmp";
            File.WriteAllBytes(temp, _protector.Protect(payload));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Disk yazılamazsa oturum bellekte sürer (yalnızca yeniden başlatmada kaybolur).
            _logger.LogWarning(ex, "Oturum diske yazılamadı");
        }
    }

    private BffSession? Load(string sessionId)
    {
        if (_directory == null)
            return null;
        var path = PathFor(sessionId);
        try
        {
            if (!File.Exists(path))
                return null;
            var stored = JsonSerializer.Deserialize<StoredSession>(_protector.Unprotect(File.ReadAllBytes(path)), Json);
            return stored is { Id: var id } && id == sessionId
                ? new BffSession(stored.Id, stored.Data, stored.LastActivityUtc)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            // Anahtar halkası değiştiyse / dosya bozuksa oturum yok sayılır (kullanıcı yeniden giriş yapar).
            _logger.LogInformation(ex, "Oturum dosyası okunamadı; yok sayılıyor");
            return null;
        }
    }

    // Dosya adı oturum kimliğinin özeti: klasör listesi kimlikleri açığa çıkarmaz, yol enjeksiyonu olmaz.
    private string PathFor(string sessionId) =>
        Path.Combine(_directory!, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId))) + ".session");

    private string? PrepareDirectory(string? configured)
    {
        var directory = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspnet", "glastok-sessions")
            : configured;
        try
        {
            if (OperatingSystem.IsWindows())
                Directory.CreateDirectory(directory);
            else
                Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var probe = Path.Combine(directory, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return directory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Oturum klasörü yazılamıyor ({Directory}); oturumlar yalnızca bellekte tutulacak", directory);
            return null;
        }
    }

    private static string NewSecret() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private sealed record TicketEntry(string SessionId, bool Persistent, DateTime ExpiresUtc);

    private sealed record StoredSession(string Id, BffSessionData Data, DateTime LastActivityUtc);
}

public sealed record BffLoginTicket(BffSession Session, bool Persistent);
