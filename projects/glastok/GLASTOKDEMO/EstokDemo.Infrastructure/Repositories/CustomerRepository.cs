using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class CustomerRepository : ICustomerRepository
{
    private readonly ApplicationDbContext _context;

    public CustomerRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Customer?> GetByIdAsync(int id)
    {
        // Soft-delete contract: edit-only callers must not see (or mutate /
        // resurrect) customers removed via DeleteAsync. PII of deleted records
        // also stops leaking through the by-id endpoint.
        return await _context.Customers
            .FirstOrDefaultAsync(c => c.Id == id && c.IsActive);
    }

    public async Task<Customer?> GetByIdIncludingInactiveAsync(int id)
    {
        return await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<IEnumerable<Customer>> GetAllAsync()
    {
        return await _context.Customers.OrderBy(c => c.Name).ToListAsync();
    }

    public async Task<IEnumerable<Customer>> GetActiveAsync()
    {
        // Cap eklendi — dropdown use-case'i icin yeterli; tum musteri PII'sini tek
        // istekte sizdirma vektoru olusturmasin.
        return await _context.Customers
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Take(500)
            .ToListAsync();
    }

    public async Task<IEnumerable<Customer>> SearchAsync(string searchTerm)
        => await SearchAsync(searchTerm, 20, CancellationToken.None);

    public async Task<IEnumerable<Customer>> SearchAsync(
        string searchTerm,
        int take,
        CancellationToken cancellationToken)
    {
        var term = (searchTerm ?? string.Empty).Trim();
        take = Math.Clamp(take, 1, 50);
        if (term.Length == 0)
        {
            return await _context.Customers
                .AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        term = term[..Math.Min(term.Length, 100)];

        // ToLower() SQL'e LOWER() olarak cevirildiginde collation index'i devre disi birakir.
        // EF.Functions.Like + collation tabanli case-insensitivity (default SQL Server CI_AS).
        var escaped = term
            .Replace("[", "[[]")
            .Replace("%", "[%]")
            .Replace("_", "[_]");
        var pattern = $"%{escaped}%";
        var prefixPattern = $"{escaped}%";
        return await _context.Customers
            .AsNoTracking()
            .Where(c => c.IsActive &&
                (EF.Functions.Like(c.Name, pattern) ||
                 (c.CompanyName != null && EF.Functions.Like(c.CompanyName, pattern)) ||
                 (c.TaxNumber != null && EF.Functions.Like(c.TaxNumber, pattern)) ||
                 (c.Phone != null && EF.Functions.Like(c.Phone, pattern))))
            .OrderBy(c => c.TaxNumber == term ? 0
                : EF.Functions.Like(c.Name, prefixPattern) ? 1
                : c.CompanyName != null && EF.Functions.Like(c.CompanyName, prefixPattern) ? 2
                : 3)
            .ThenBy(c => c.Name)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IEnumerable<Customer> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, string? searchTerm = null)
        => await GetPagedAsync(pageNumber, pageSize, searchTerm, CancellationToken.None);

    public async Task<(IEnumerable<Customer> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm,
        CancellationToken cancellationToken)
    {
        // Batch 6 fix#7 — soft-delete contract: pasif (IsActive=false) müşterileri listeden
        // hariç tut. Repository'nin diğer yolları (GetByIdAsync/GetActiveAsync/SearchAsync/
        // ExistsAsync/TaxNumberExistsAsync) zaten IsActive filtreli; liste yolu eksikti ve
        // silinen müşteri aktif butonlarla görünüp düzenleme çıkmazına yol açıyordu.
        var query = _context.Customers.AsNoTracking().Where(c => c.IsActive);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.ToLower();
            query = query.Where(c =>
                c.Name.ToLower().Contains(term) ||
                (c.CompanyName != null && c.CompanyName.ToLower().Contains(term)) ||
                (c.TaxNumber != null && c.TaxNumber.Contains(term)) ||
                (c.Phone != null && c.Phone.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Customer> AddAsync(Customer customer)
    {
        await _context.Customers.AddAsync(customer);
        return customer;
    }

    public Task UpdateAsync(Customer customer)
    {
        _context.Customers.Update(customer);
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(int id)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer != null)
            customer.IsActive = false;
    }

    public async Task<bool> ExistsAsync(int id)
    {
        // Soft-delete (IsActive=false) musterilere yeni siparis/fatura acilmamasi icin
        // existence check IsActive filtresini icermeli.
        return await _context.Customers.AnyAsync(c => c.Id == id && c.IsActive);
    }

    public async Task<bool> TaxNumberExistsAsync(string taxNumber, int? excludeId = null)
    {
        return await _context.Customers
            .Where(c => c.TaxNumber == taxNumber && c.IsActive)
            .Where(c => excludeId == null || c.Id != excludeId)
            .AnyAsync();
    }
}
