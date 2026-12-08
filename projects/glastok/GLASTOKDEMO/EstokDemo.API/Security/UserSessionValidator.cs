using System.Security.Claims;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EstokDemo.API.Security;

/// <summary>
/// GÜV-02 / GÜV-03: JWT imzası geçerli olsa da kullanıcı pasifleştirildiyse veya güvenlik damgası
/// değiştiyse (rol / izin / şifre değişikliği) token reddedilir. Önceden pasif kullanıcı token
/// süresince (120 dk) okuma ve yazma yapabiliyordu. Kullanıcı başına durum kısa süre önbelleklenir;
/// bu API kopyasındaki değişikliklerde önbellek hemen temizlenir.
/// </summary>
public sealed class UserSessionValidator
{
    public const string SecurityStampClaim = "sstamp";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private readonly ApplicationDbContext _context;
    private readonly IMemoryCache _cache;

    public UserSessionValidator(ApplicationDbContext context, IMemoryCache cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<bool> IsValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return false;

        // Damgasız (bu sürümden önce verilmiş) token reddedilir; istemci refresh ile yenisini alır.
        var tokenStamp = principal.FindFirstValue(SecurityStampClaim);
        if (string.IsNullOrEmpty(tokenStamp))
            return false;

        var state = await _cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new SessionState(u.IsActive, u.SecurityStamp))
                .FirstOrDefaultAsync(cancellationToken);
        });

        return state is { IsActive: true } && string.Equals(state.SecurityStamp, tokenStamp, StringComparison.Ordinal);
    }

    public void Invalidate(int userId) => _cache.Remove(CacheKey(userId));

    private static string CacheKey(int userId) => $"user-session:{userId}";

    private sealed record SessionState(bool IsActive, string SecurityStamp);
}
