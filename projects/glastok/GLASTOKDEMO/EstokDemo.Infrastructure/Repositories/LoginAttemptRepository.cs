using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class LoginAttemptRepository : ILoginAttemptRepository
{
    // Kilidi biten ve bu süredir başarısız deneme almayan satırlar temizlenir.
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly ApplicationDbContext _context;

    public LoginAttemptRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<DateTime?> GetLockedUntilAsync(
        IReadOnlyCollection<string> keys,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        return await _context.LoginAttempts
            .AsNoTracking()
            .Where(a => keys.Contains(a.Key) && a.LockedUntil != null && a.LockedUntil > now)
            .MaxAsync(a => a.LockedUntil, cancellationToken);
    }

    public async Task RegisterFailureAsync(
        string key,
        DateTime now,
        int threshold,
        TimeSpan window,
        TimeSpan lockDuration,
        CancellationToken cancellationToken = default)
    {
        var windowStart = now - window;
        var lockUntil = now + lockDuration;

        if (_context.Database.IsSqlServer())
        {
            // Tek ifade + HOLDLOCK: aynı anahtara eşzamanlı denemeler sayacı kaybetmeden artırır
            // (birden fazla API kopyasında da). UPDATE'te sağ taraflar eski değerleri görür.
            var cleanupBefore = now - Retention;
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                MERGE dbo.LoginAttempts WITH (HOLDLOCK) AS t
                USING (SELECT {key} AS [Key]) AS s ON t.[Key] = s.[Key]
                WHEN MATCHED THEN UPDATE SET
                    t.FailedCount = CASE WHEN t.LastFailureAt < {windowStart} THEN 1 ELSE t.FailedCount + 1 END,
                    t.LockedUntil = CASE
                        WHEN (CASE WHEN t.LastFailureAt < {windowStart} THEN 1 ELSE t.FailedCount + 1 END) >= {threshold}
                        THEN {lockUntil} ELSE t.LockedUntil END,
                    t.LastFailureAt = {now}
                WHEN NOT MATCHED THEN
                    INSERT ([Key], FailedCount, LastFailureAt, LockedUntil)
                    VALUES ({key}, 1, {now}, CASE WHEN 1 >= {threshold} THEN {lockUntil} ELSE NULL END);
                DELETE TOP (100) FROM dbo.LoginAttempts
                 WHERE LastFailureAt < {cleanupBefore} AND (LockedUntil IS NULL OR LockedUntil < {now});
                """, cancellationToken);
            return;
        }

        // Diğer sağlayıcılar (testler): aynı kural, atomik olmayan okuma-yazma.
        var attempt = await _context.LoginAttempts.FirstOrDefaultAsync(a => a.Key == key, cancellationToken);
        if (attempt == null)
        {
            attempt = new LoginAttempt { Key = key };
            _context.LoginAttempts.Add(attempt);
        }

        attempt.FailedCount = attempt.FailedCount == 0 || attempt.LastFailureAt < windowStart ? 1 : attempt.FailedCount + 1;
        attempt.LastFailureAt = now;
        if (attempt.FailedCount >= threshold)
            attempt.LockedUntil = lockUntil;
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task ResetAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsRelational())
        {
            await _context.LoginAttempts.Where(a => keys.Contains(a.Key)).ExecuteDeleteAsync(cancellationToken);
            return;
        }

        _context.LoginAttempts.RemoveRange(_context.LoginAttempts.Where(a => keys.Contains(a.Key)));
        await _context.SaveChangesAsync(cancellationToken);
    }
}
