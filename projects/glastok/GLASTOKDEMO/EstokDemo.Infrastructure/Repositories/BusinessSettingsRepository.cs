using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class BusinessSettingsRepository : IBusinessSettingsRepository
{
    private readonly ApplicationDbContext _context;

    public BusinessSettingsRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<BusinessSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _context.BusinessSettings
            .FirstOrDefaultAsync(s => s.Id == BusinessSettings.SingletonId, cancellationToken);
        if (settings != null)
            return settings;

        // Tohum satırı silinmiş veya migration dışı kurulan veritabanı: varsayılanlarla başlat.
        settings = new BusinessSettings();
        _context.BusinessSettings.Add(settings);
        return settings;
    }
}
