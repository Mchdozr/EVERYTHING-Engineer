using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface ICustomerService
{
    Task<PagedResultDto<CustomerDto>> GetCustomersAsync(int pageNumber, int pageSize, string? searchTerm = null);
    Task<PagedResultDto<CustomerDto>> GetCustomersAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm,
        CancellationToken cancellationToken);
    Task<CustomerDto?> GetCustomerByIdAsync(int id);
    Task<IEnumerable<CustomerDto>> SearchCustomersAsync(string searchTerm);
    Task<IEnumerable<CustomerDto>> SearchCustomersAsync(
        string searchTerm,
        int pageSize,
        CancellationToken cancellationToken);
    Task<IEnumerable<CustomerDto>> GetActiveCustomersAsync();
    Task<CustomerDto> CreateCustomerAsync(CreateCustomerDto dto);
    Task UpdateCustomerAsync(int id, UpdateCustomerDto dto);
    Task DeleteCustomerAsync(int id);
}
