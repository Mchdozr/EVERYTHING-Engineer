using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(int id);

    /// <summary>
    /// Pasif (silinmiş) müşteriler dahil, salt okunur. Geçmiş belgelerin (fatura PDF'i) alıcı
    /// bilgisi müşteri sonradan silinse de basılabilsin diye; düzenleme akışlarında kullanmayın.
    /// </summary>
    Task<Customer?> GetByIdIncludingInactiveAsync(int id);
    Task<IEnumerable<Customer>> GetAllAsync();
    Task<IEnumerable<Customer>> GetActiveAsync();
    Task<IEnumerable<Customer>> SearchAsync(string searchTerm);
    Task<IEnumerable<Customer>> SearchAsync(string searchTerm, int take, CancellationToken cancellationToken);
    Task<(IEnumerable<Customer> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, string? searchTerm = null);
    Task<(IEnumerable<Customer> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm,
        CancellationToken cancellationToken);
    Task<Customer> AddAsync(Customer customer);
    Task UpdateAsync(Customer customer);
    Task DeleteAsync(int id);
    Task<bool> ExistsAsync(int id);
    Task<bool> TaxNumberExistsAsync(string taxNumber, int? excludeId = null);
}
