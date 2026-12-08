using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class UnitOfMeasureRepository : IUnitOfMeasureRepository
{
    private readonly ApplicationDbContext _context;

    public UnitOfMeasureRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        await _context.Units.AsNoTracking()
            .Where(u => includeInactive || u.IsActive)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);

    public Task<UnitOfMeasure?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _context.Units.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<bool> CodeExistsAsync(string code, int? excludeId = null, CancellationToken cancellationToken = default) =>
        _context.Units.AnyAsync(u => u.Code == code && (excludeId == null || u.Id != excludeId), cancellationToken);

    public Task<bool> IsInUseAsync(int id, CancellationToken cancellationToken = default) =>
        _context.Products.IgnoreQueryFilters().AnyAsync(p => p.UnitId == id, cancellationToken);

    public void Add(UnitOfMeasure unit) => _context.Units.Add(unit);
}
