using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class CompanyProfileRepository : ICompanyProfileRepository
{
    private readonly ApplicationDbContext _context;

    public CompanyProfileRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<CompanyProfile?> GetActiveAsync()
    {
        return await _context.CompanyProfiles
            .FirstOrDefaultAsync(c => c.IsActive);
    }

    public async Task<CompanyProfile?> GetByIdAsync(int id)
    {
        return await _context.CompanyProfiles.FindAsync(id);
    }

    public async Task<CompanyProfile> AddAsync(CompanyProfile profile)
    {
        await _context.CompanyProfiles.AddAsync(profile);
        return profile;
    }

    public Task UpdateAsync(CompanyProfile profile)
    {
        _context.CompanyProfiles.Update(profile);
        return Task.CompletedTask;
    }
}
