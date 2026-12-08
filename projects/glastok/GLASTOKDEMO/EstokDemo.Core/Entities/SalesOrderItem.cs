namespace EstokDemo.Core.Entities;

public class SalesOrderItem
{
    public int Id { get; set; }
    public int SalesOrderId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductCode { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    // FON-18: belge anındaki birim (ürünün birimi sonradan değişse de belge aynı kalır).
    public string UnitSymbol { get; set; } = "adet";
    public decimal UnitPrice { get; set; }
    public decimal VatRate { get; set; } = 20;
    public decimal VatAmount { get; set; }
    public decimal DiscountRate { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal LineTotal { get; set; }

    // Navigation properties
    public SalesOrder? SalesOrder { get; set; }
    public Product? Product { get; set; }

    public void Calculate()
    {
        // Line-level rounding (2 ondalık) — TR e-fatura/UBL-TR ve VUK normu "banker's rounding"
        // (ToEven). InvoiceItem.Calculate ile aynı kuralı paylasir.
        var baseAmount = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.ToEven);
        DiscountAmount = Math.Round(baseAmount * (DiscountRate / 100m), 2, MidpointRounding.ToEven);
        var afterDiscount = baseAmount - DiscountAmount;
        VatAmount = Math.Round(afterDiscount * (VatRate / 100m), 2, MidpointRounding.ToEven);
        LineTotal = afterDiscount + VatAmount;
    }
}
