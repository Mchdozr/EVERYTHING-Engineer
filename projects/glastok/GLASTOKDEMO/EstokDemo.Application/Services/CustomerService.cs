using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Application.Services;

public class CustomerService : ICustomerService
{
    private readonly ICustomerRepository _customerRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CustomerService(ICustomerRepository customerRepository, IUnitOfWork unitOfWork, IMapper mapper)
    {
        _customerRepository = customerRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<PagedResultDto<CustomerDto>> GetCustomersAsync(int pageNumber, int pageSize, string? searchTerm = null)
        => await GetCustomersAsync(pageNumber, pageSize, searchTerm, CancellationToken.None);

    public async Task<PagedResultDto<CustomerDto>> GetCustomersAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm,
        CancellationToken cancellationToken)
    {
        (pageNumber, pageSize) = Common.PaginationGuards.Clamp(pageNumber, pageSize);

        var (items, totalCount) = await _customerRepository.GetPagedAsync(
            pageNumber,
            pageSize,
            searchTerm,
            cancellationToken);
        return new PagedResultDto<CustomerDto>
        {
            Items = _mapper.Map<List<CustomerDto>>(items),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<CustomerDto?> GetCustomerByIdAsync(int id)
    {
        var customer = await _customerRepository.GetByIdAsync(id);
        return customer == null ? null : _mapper.Map<CustomerDto>(customer);
    }

    public async Task<IEnumerable<CustomerDto>> SearchCustomersAsync(string searchTerm)
        => await SearchCustomersAsync(searchTerm, 20, CancellationToken.None);

    public async Task<IEnumerable<CustomerDto>> SearchCustomersAsync(
        string searchTerm,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var customers = await _customerRepository.SearchAsync(
            searchTerm,
            Math.Clamp(pageSize, 1, 50),
            cancellationToken);
        return _mapper.Map<IEnumerable<CustomerDto>>(customers);
    }

    public async Task<IEnumerable<CustomerDto>> GetActiveCustomersAsync()
    {
        var customers = await _customerRepository.GetActiveAsync();
        return _mapper.Map<IEnumerable<CustomerDto>>(customers);
    }

    public async Task<CustomerDto> CreateCustomerAsync(CreateCustomerDto dto)
    {
        if (!string.IsNullOrEmpty(dto.TaxNumber))
        {
            if (await _customerRepository.TaxNumberExistsAsync(dto.TaxNumber))
                throw new InvalidOperationException("Bu vergi numarası zaten kayıtlı.");
        }

        var customer = _mapper.Map<Customer>(dto);
        customer.CreatedAt = DateTime.UtcNow;
        customer.IsActive = true;

        await _customerRepository.AddAsync(customer);
        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<CustomerDto>(customer);
    }

    public async Task UpdateCustomerAsync(int id, UpdateCustomerDto dto)
    {
        var customer = await _customerRepository.GetByIdAsync(id)
            ?? throw new InvalidOperationException("Müşteri bulunamadı.");

        if (!string.IsNullOrEmpty(dto.TaxNumber))
        {
            if (await _customerRepository.TaxNumberExistsAsync(dto.TaxNumber, id))
                throw new InvalidOperationException("Bu vergi numarası başka bir müşteride kayıtlı.");
        }

        // FON-15: eski formla kaydetme, arada yapılan değişikliği ezmesin.
        if (dto.RowVersion is { Length: > 0 })
        {
            _unitOfWork.ExpectOriginalValue(customer, nameof(Customer.RowVersion), dto.RowVersion);
        }

        customer.Type = (CustomerType)dto.Type;
        customer.Name = dto.Name;
        customer.CompanyName = dto.CompanyName;
        customer.TaxNumber = dto.TaxNumber;
        customer.TaxOffice = dto.TaxOffice;
        customer.Phone = dto.Phone;
        customer.Email = dto.Email;
        customer.Address = dto.Address;
        customer.City = dto.City;
        customer.District = dto.District;
        customer.PostalCode = dto.PostalCode;
        customer.Notes = dto.Notes;
        // IsActive deliberately NOT mapped from update DTO — only DeleteCustomerAsync
        // (gated by CanDeleteCustomers) is allowed to flip this flag.
        customer.UpdatedAt = DateTime.UtcNow;

        await _customerRepository.UpdateAsync(customer);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteCustomerAsync(int id)
    {
        // Var olmayan / soft-deleted ID icin sessizce 204 doniyorduk; bu HTTP semantiginde
        // 404 olmali. Repository.DeleteAsync no-op yaptigi icin, oncesinde explicit kontrol.
        var customer = await _customerRepository.GetByIdAsync(id)
            ?? throw new EstokDemo.Core.Exceptions.NotFoundException("Müşteri", id);

        await _customerRepository.DeleteAsync(id);
        await _unitOfWork.SaveChangesAsync();
    }
}
