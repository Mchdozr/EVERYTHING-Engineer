using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Mappings;

public class SalesOrderMappingProfile : Profile
{
    public SalesOrderMappingProfile()
    {
        CreateMap<SalesOrder, SalesOrderDto>()
            .ForMember(dest => dest.CustomerName, opt => opt.MapFrom(src => src.Customer != null ? src.Customer.DisplayName : ""))
            .ForMember(dest => dest.WarehouseName, opt => opt.MapFrom(src => src.Warehouse != null ? src.Warehouse.Name : null))
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => (int)src.Status))
            .ForMember(dest => dest.StatusText, opt => opt.MapFrom(src => GetStatusText(src.Status)))
            .ForMember(dest => dest.FulfillmentStatus, opt => opt.MapFrom(src => (int)src.FulfillmentStatus))
            .ForMember(dest => dest.FulfillmentStatusText, opt => opt.MapFrom(src => GetFulfillmentStatusText(src.FulfillmentStatus)))
            .ForMember(dest => dest.CreatedByUsername, opt => opt.MapFrom(src => src.CreatedByUser != null ? src.CreatedByUser.Username : ""));

        CreateMap<SalesOrderItem, SalesOrderItemDto>();
    }

    private static string GetStatusText(OrderStatus status) => status switch
    {
        OrderStatus.Draft => "Taslak",
        OrderStatus.Confirmed => "Onaylandı",
        OrderStatus.Invoiced => "Faturalandı",
        OrderStatus.Cancelled => "İptal",
        _ => status.ToString()
    };

    private static string GetFulfillmentStatusText(FulfillmentStatus status) => status switch
    {
        FulfillmentStatus.None => "Bekliyor",
        FulfillmentStatus.Preparing => "Hazırlanıyor",
        FulfillmentStatus.Packed => "Paketlendi",
        FulfillmentStatus.Shipped => "Kargoda",
        FulfillmentStatus.Delivered => "Teslim Edildi",
        _ => status.ToString()
    };
}
