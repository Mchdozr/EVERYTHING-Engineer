using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Mappings;

/// <summary>
/// Product entity ile DTO'lar arası mapping profili
/// </summary>
public class ProductMappingProfile : Profile
{
    public ProductMappingProfile()
    {
        CreateMap<Product, ProductDto>()
            .ForMember(dest => dest.Code, opt => opt.MapFrom(src => src.Code.Value))
            .ForMember(dest => dest.Barcode, opt => opt.MapFrom(src => src.Barcode != null ? src.Barcode.Value : null))
            .ForMember(dest => dest.UnitPrice, opt => opt.MapFrom(src => src.UnitPrice.Amount))
            .ForMember(dest => dest.CategoryName, opt => opt.MapFrom(src => src.Category != null ? src.Category.Name : null))
            // FON-18: birim (yüklenmemişse Adet).
            .ForMember(dest => dest.UnitSymbol, opt => opt.MapFrom(src => src.Unit != null ? src.Unit.Symbol : "adet"))
            .ForMember(dest => dest.UnitName, opt => opt.MapFrom(src => src.Unit != null ? src.Unit.Name : "Adet"))
            .ForMember(dest => dest.UnitDecimals, opt => opt.MapFrom(src => src.Unit != null ? src.Unit.DecimalPlaces : 0));
    }
}

