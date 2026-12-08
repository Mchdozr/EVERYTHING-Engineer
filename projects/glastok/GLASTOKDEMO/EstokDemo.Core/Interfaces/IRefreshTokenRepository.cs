using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IRefreshTokenRepository
{
    Task<RefreshToken> AddAsync(RefreshToken refreshToken);
    Task<RefreshToken?> GetByTokenAsync(string token);
    Task<IEnumerable<RefreshToken>> GetByUserIdAsync(int userId);
    Task<IEnumerable<RefreshToken>> GetActiveByUserIdAsync(int userId);
    Task UpdateAsync(RefreshToken refreshToken);
    Task RevokeAllByUserIdAsync(int userId, string? reason = null, string? ipAddress = null);
    Task DeleteExpiredAsync();
}
