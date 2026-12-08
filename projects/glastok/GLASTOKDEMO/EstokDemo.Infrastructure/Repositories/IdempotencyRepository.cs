using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class IdempotencyRepository : IIdempotencyRepository
{
    private readonly ApplicationDbContext _context;

    public IdempotencyRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IdempotencyRecord?> FindAsync(int userId, string key)
        => await _context.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Key == key);

    public async Task AddAsync(IdempotencyRecord record)
        => await _context.IdempotencyRecords.AddAsync(record);

    public async Task DeleteOlderThanAsync(DateTime cutoff)
    {
        if (_context.Database.IsRelational())
        {
            await _context.IdempotencyRecords.Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync();
            return;
        }

        _context.IdempotencyRecords.RemoveRange(_context.IdempotencyRecords.Where(r => r.CreatedAt < cutoff));
        await _context.SaveChangesAsync();
    }
}
