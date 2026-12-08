using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class SalesOrderDto
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int? WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public int Status { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public decimal SubTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public string? Notes { get; set; }
    public string? DeliveryAddress { get; set; }
    public int FulfillmentStatus { get; set; }
    public string FulfillmentStatusText { get; set; } = string.Empty;
    public string CreatedByUsername { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<SalesOrderItemDto> Items { get; set; } = new();
}

public class SalesOrderItemDto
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
}

public class CreateSalesOrderDto
{
    [Required]
    public int CustomerId { get; set; }

    public int? WarehouseId { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }

    [StringLength(500)]
    public string? DeliveryAddress { get; set; }

    [Required]
    [MinLength(1, ErrorMessage = "Lütfen en az bir ürün ekleyin")]
    public List<CreateSalesOrderItemDto> Items { get; set; } = new();
}

public class CreateSalesOrderItemDto
{
    [Required]
    public int ProductId { get; set; }

    [Range(0.001, 1_000_000.0, ErrorMessage = "Miktar 0'dan büyük ve en fazla 1.000.000 olmalı")]
    public decimal Quantity { get; set; }

    [Range(0, double.MaxValue)]
    public decimal UnitPrice { get; set; }

    [Range(0, 100)]
    public decimal VatRate { get; set; } = 20;

    [Range(0, 100)]
    public decimal DiscountRate { get; set; }
}

public class UpdateFulfillmentStatusDto
{
    [Required]
    [Range(0, 4)]
    public int Status { get; set; }
}
