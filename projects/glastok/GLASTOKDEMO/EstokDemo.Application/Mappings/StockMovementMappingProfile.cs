using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Mappings;

/// <summary>
/// StockMovement entity ile DTO'lar arası mapping profili
/// </summary>
public class StockMovementMappingProfile : Profile
{
    public StockMovementMappingProfile()
    {
        CreateMap<StockMovement, StockMovementDto>()
            .ForMember(dest => dest.ProductName, opt => opt.MapFrom(src => src.Product != null ? src.Product.Name : null))
            .ForMember(dest => dest.UnitSymbol, opt => opt.MapFrom(src => src.Product != null && src.Product.Unit != null ? src.Product.Unit.Symbol : "adet"))
            .ForMember(dest => dest.WarehouseName, opt => opt.MapFrom(src => src.Warehouse != null ? src.Warehouse.Name : null))
            .ForMember(dest => dest.DestinationWarehouseName, opt => opt.MapFrom(src => src.DestinationWarehouse != null ? src.DestinationWarehouse.Name : null))
            .ForMember(dest => dest.UserName, opt => opt.MapFrom(src => src.User != null ? src.User.Username : null));
    }
}

