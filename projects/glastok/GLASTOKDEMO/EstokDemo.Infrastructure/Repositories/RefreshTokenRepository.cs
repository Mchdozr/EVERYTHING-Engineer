using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly ApplicationDbContext _context;

    public RefreshTokenRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<RefreshToken> AddAsync(RefreshToken refreshToken)
    {
        // Atomicity-fix: defer SaveChanges to the UoW commit when an enclosing transaction
        // is active (token rotation in AuthController.RefreshToken / UsersController.UpdatePermissions
        // wraps Add+Update in one transaction). Legacy callers without a transaction still get
        // an auto-commit so their behavior is unchanged.
        _context.RefreshTokens.Add(refreshToken);
        if (_context.Database.CurrentTransaction == null)
        {
            await _context.SaveChangesAsync();
        }
        return refreshToken;
    }

    public async Task<RefreshToken?> GetByTokenAsync(string token)
    {
        // Caller raw token gonderiyor — DB'de hash saklandigi icin hash'leyip arariz.
        var hashed = RefreshToken.HashToken(token);
        return await _context.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Token == hashed);
    }

    public async Task<IEnumerable<RefreshToken>> GetByUserIdAsync(int userId)
    {
        return await _context.RefreshTokens
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<RefreshToken>> GetActiveByUserIdAsync(int userId)
    {
        return await _context.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();
    }

    public async Task UpdateAsync(RefreshToken refreshToken)
    {
        // Tracked entities are auto-detected by EF; only Mark Modified for detached.
        // SaveChanges is deferred when a transaction is active.
        var entry = _context.Entry(refreshToken);
        if (entry.State == Microsoft.EntityFrameworkCore.EntityState.Detached)
        {
            _context.RefreshTokens.Update(refreshToken);
        }
        if (_context.Database.CurrentTransaction == null)
        {
            await _context.SaveChangesAsync();
        }
    }

    public async Task RevokeAllByUserIdAsync(int userId, string? reason = null, string? ipAddress = null)
    {
        var activeTokens = await _context.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null)
            .ToListAsync();

        foreach (var token in activeTokens)
        {
            token.Revoke(reason, ipAddress);
        }

        // Defer SaveChanges to the enclosing UoW transaction when present so the
        // mutation+revoke+audit triple is atomic.
        if (_context.Database.CurrentTransaction == null)
        {
            await _context.SaveChangesAsync();
        }
    }

    public async Task DeleteExpiredAsync()
    {
        // Delete tokens that have been expired for more than 7 days
        var cutoffDate = DateTime.UtcNow.AddDays(-7);

        var expiredTokens = await _context.RefreshTokens
            .Where(r => r.ExpiresAt < cutoffDate)
            .ToListAsync();

        _context.RefreshTokens.RemoveRange(expiredTokens);
        await _context.SaveChangesAsync();
    }
}
