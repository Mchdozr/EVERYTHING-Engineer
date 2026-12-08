using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Application.Services;

/// <summary>
/// Application service implementation for warehouse operations.
/// </summary>
public class WarehouseService : IWarehouseService
{
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockLevelRepository _stockLevelRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public WarehouseService(
        IWarehouseRepository warehouseRepository,
        IStockLevelRepository stockLevelRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _warehouseRepository = warehouseRepository;
        _stockLevelRepository = stockLevelRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<WarehouseDto>> GetWarehousesAsync()
    {
        var warehouses = await _warehouseRepository.GetActiveAsync();
        return _mapper.Map<IEnumerable<WarehouseDto>>(warehouses);
    }

    /// <inheritdoc/>
    public async Task<WarehouseDto?> GetWarehouseByIdAsync(int id)
    {
        var warehouse = await _warehouseRepository.GetByIdAsync(id);
        return warehouse != null ? _mapper.Map<WarehouseDto>(warehouse) : null;
    }

    /// <inheritdoc/>
    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseDto dto)
    {
        // Check for duplicate warehouse code - direct database check (more efficient)
        if (await _warehouseRepository.CodeExistsAsync(dto.Code))
        {
            throw new ValidationException("Bu depo kodu zaten kullanılıyor.");
        }

        var warehouse = new Warehouse
        {
            Name = dto.Name,
            Code = dto.Code,
            Address = dto.Address,
            IsActive = true
        };

        await _warehouseRepository.AddAsync(warehouse);
        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<WarehouseDto>(warehouse);
    }

    /// <inheritdoc/>
    public async Task UpdateWarehouseAsync(int id, UpdateWarehouseDto dto)
    {
        var warehouse = await _warehouseRepository.GetByIdAsync(id);
        if (warehouse == null)
        {
            throw new NotFoundException("Depo", id);
        }

        // Check for duplicate warehouse code (excluding self) - direct database check (more efficient)
        if (await _warehouseRepository.CodeExistsAsync(dto.Code, id))
        {
            throw new ValidationException("Bu depo kodu zaten kullanılıyor.");
        }

        warehouse.Name = dto.Name;
        warehouse.Code = dto.Code;
        warehouse.Address = dto.Address;

        await _warehouseRepository.UpdateAsync(warehouse);
        await _unitOfWork.SaveChangesAsync();
    }

    /// <inheritdoc/>
    public async Task DeleteWarehouseAsync(int id)
    {
        var warehouse = await _warehouseRepository.GetByIdAsync(id);
        if (warehouse == null)
        {
            throw new NotFoundException("Depo", id);
        }

        // Audit High #2: İçinde stok bulunan depo silinince (soft-delete) StockLevel/hareket
        // kayıtları öksüz kalıyor, o stoğa hiçbir formdan ulaşılamıyor (hayalet stok) ve
        // stok raporu depo listesiyle çelişiyordu. Stok varken silmeyi engelle.
        var stockLevels = await _stockLevelRepository.GetByWarehouseIdAsync(id);
        var totalQuantity = stockLevels.Sum(sl => sl.Quantity);
        if (totalQuantity > 0)
        {
            throw new ValidationException(
                $"Bu depoda {totalQuantity} adet stok var. Silmeden önce stoğu başka bir depoya transfer edin veya çıkışını yapın.");
        }

        await _warehouseRepository.DeleteAsync(id);
        await _unitOfWork.SaveChangesAsync();
    }
}

