using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Mappings;

/// <summary>
/// Warehouse entity ile DTO'lar arası mapping profili
/// </summary>
public class WarehouseMappingProfile : Profile
{
    public WarehouseMappingProfile()
    {
        CreateMap<Warehouse, WarehouseDto>();
    }
}

