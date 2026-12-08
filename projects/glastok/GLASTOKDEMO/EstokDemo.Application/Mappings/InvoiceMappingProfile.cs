using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Mappings;

public class InvoiceMappingProfile : Profile
{
    public InvoiceMappingProfile()
    {
        CreateMap<Invoice, InvoiceDto>()
            .ForMember(dest => dest.CustomerName, opt => opt.MapFrom(src => src.Customer != null ? src.Customer.DisplayName : ""))
            .ForMember(dest => dest.SalesOrderNumber, opt => opt.MapFrom(src => src.SalesOrder != null ? src.SalesOrder.OrderNumber : null))
            .ForMember(dest => dest.WarehouseName, opt => opt.MapFrom(src => src.Warehouse != null ? src.Warehouse.Name : null))
            .ForMember(dest => dest.Type, opt => opt.MapFrom(src => (int)src.Type))
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => (int)src.Status))
            .ForMember(dest => dest.StatusText, opt => opt.MapFrom(src => GetStatusText(src.Status)))
            .ForMember(dest => dest.CreatedByUsername, opt => opt.MapFrom(src => src.CreatedByUser != null ? src.CreatedByUser.Username : ""))
            // GUVENLIK: Customer full PII (TaxNumber, Phone, Email, Address) Invoice response'unda
            // gozukmesin — CanViewInvoices izinli kullanici CanViewCustomers'siz da goremeyecek.
            // CustomerName string'i UI icin yeterli.
            .ForMember(dest => dest.Customer, opt => opt.Ignore())
            .ForMember(dest => dest.EInvoiceScenario, opt => opt.MapFrom(src => src.EInvoiceScenario.HasValue ? src.EInvoiceScenario.Value.ToString() : null))
            .ForMember(dest => dest.EInvoiceDocumentStatus, opt => opt.MapFrom(src => src.EInvoiceDocumentStatus.ToString()));

        CreateMap<InvoiceItem, InvoiceItemDto>()
            // CurrentStock, faturanin kesilecegi DEPOyu yansitmali. Tum depolar toplami,
            // kullaniciya "yeterli stok var" gostermesine ragmen IssueStock seçilen depoda
            // olmadigi icin patliyordu. Invoice.WarehouseId set degilse (eski/anomali kayit)
            // tum depolar toplami fallback.
            .ForMember(dest => dest.CurrentStock, opt => opt.MapFrom(src =>
                src.Product == null
                    ? 0
                    : (src.Invoice != null && src.Invoice.WarehouseId.HasValue
                        ? (src.Product.StockLevels
                            .Where(sl => sl.WarehouseId == src.Invoice.WarehouseId.Value)
                            .Select(sl => (decimal?)sl.AvailableQuantity)
                            .FirstOrDefault() ?? 0)
                        : src.Product.StockQuantity)));
    }

    private static string GetStatusText(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Draft => "Taslak",
        InvoiceStatus.Issued => "Kesildi",
        InvoiceStatus.Cancelled => "İptal",
        _ => status.ToString()
    };
}
