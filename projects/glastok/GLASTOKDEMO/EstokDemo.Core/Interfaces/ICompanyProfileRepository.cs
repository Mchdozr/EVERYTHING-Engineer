using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface ICompanyProfileRepository
{
    Task<CompanyProfile?> GetActiveAsync();
    Task<CompanyProfile?> GetByIdAsync(int id);
    Task<CompanyProfile> AddAsync(CompanyProfile profile);
    Task UpdateAsync(CompanyProfile profile);
}
