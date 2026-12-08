using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

/// <summary>
/// Depo işlemleri için application service interface
/// </summary>
public interface IWarehouseService
{
    Task<IEnumerable<WarehouseDto>> GetWarehousesAsync();
    Task<WarehouseDto?> GetWarehouseByIdAsync(int id);
    Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseDto dto);
    Task UpdateWarehouseAsync(int id, UpdateWarehouseDto dto);
    Task DeleteWarehouseAsync(int id);
}

