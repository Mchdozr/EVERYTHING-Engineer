using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IIdempotencyRepository
{
    Task<IdempotencyRecord?> FindAsync(int userId, string key);

    /// <summary>Kaydı ekler (SaveChanges çağıranın). Aynı (kullanıcı, anahtar) ikinci kez eklenemez.</summary>
    Task AddAsync(IdempotencyRecord record);

    Task DeleteOlderThanAsync(DateTime cutoff);
}
