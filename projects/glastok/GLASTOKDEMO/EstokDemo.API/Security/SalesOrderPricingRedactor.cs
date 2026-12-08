using EstokDemo.Application.DTOs;

namespace EstokDemo.API.Security;

/// <summary>
/// Depo rolleri API yanitiyla tutarliliklari gormemeli — tutarlilik alanlarini sifirlar.
/// </summary>
public static class SalesOrderPricingRedactor
{
    public static void Apply(SalesOrderDto dto)
    {
        dto.SubTotal = dto.VatTotal = dto.GrandTotal = dto.DiscountTotal = 0;
        foreach (var item in dto.Items)
        {
            item.UnitPrice = item.VatAmount = item.DiscountAmount = item.LineTotal = 0;
            item.VatRate = 0;
            item.DiscountRate = 0;
        }
    }
}
