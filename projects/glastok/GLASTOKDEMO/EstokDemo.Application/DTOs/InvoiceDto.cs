using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class InvoiceDto
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public int Type { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int? SalesOrderId { get; set; }
    public string? SalesOrderNumber { get; set; }
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public int Status { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public DateTime IssueDate { get; set; }
    public DateTime? DueDate { get; set; }
    public decimal SubTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public string? Notes { get; set; }
    public string CreatedByUsername { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? EInvoiceId { get; set; }
    public string? EInvoiceStatus { get; set; }
    public Guid? EInvoiceUuid { get; set; }
    public string? EInvoiceScenario { get; set; }
    public string EInvoiceDocumentStatus { get; set; } = "None";
    public DateTime? EInvoiceSentAt { get; set; }
    public DateTime? EInvoiceAcceptedAt { get; set; }
    public List<InvoiceItemDto> Items { get; set; } = new();
    public CustomerDto? Customer { get; set; }
}

public class InvoiceItemDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductCode { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    /// <summary>FON-18: belge anındaki birim sembolü (adet, m, kg...).</summary>
    public string UnitSymbol { get; set; } = "adet";
    public decimal UnitPrice { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal DiscountRate { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
    public decimal CurrentStock { get; set; }
}

public class CreateInvoiceDto
{
    [Required]
    public int CustomerId { get; set; }

    public int? SalesOrderId { get; set; }
    public int? WarehouseId { get; set; }
    public DateTime? DueDate { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }

    [Required]
    [MinLength(1, ErrorMessage = "Lütfen en az bir ürün ekleyin")]
    public List<CreateInvoiceItemDto> Items { get; set; } = new();
}

public class CreateInvoiceItemDto
{
    [Required]
    public int ProductId { get; set; }

    // FON-18: ondalık miktar (2,5 m); birimin ondalık sınırı ürün üzerinde kontrol edilir.
    [Range(0.001, 1_000_000.0)]
    public decimal Quantity { get; set; }

    [Range(0, double.MaxValue)]
    public decimal UnitPrice { get; set; }

    [Range(0, 100)]
    public decimal VatRate { get; set; } = 20;

    [Range(0, 100)]
    public decimal DiscountRate { get; set; }
}

public class CreateInvoiceFromOrderDto
{
    [Required]
    public int SalesOrderId { get; set; }

    public int? WarehouseId { get; set; }
    public DateTime? DueDate { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}
