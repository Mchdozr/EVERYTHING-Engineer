namespace EstokDemo.Application.DTOs;

/// <summary>
/// DTO for displaying stock levels of a product across different warehouses.
/// </summary>
public class ProductStockLevelDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    /// <summary>Depodaki fiziksel miktar.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Onaylı siparişler için rezerve.</summary>
    public decimal ReservedQuantity { get; set; }
    /// <summary>Rezerve düşülmüş satılabilir (Quantity - Reserved).</summary>
    public decimal AvailableQuantity { get; set; }
    /// <summary>Taslak siparişlerde bu depoda askıda bekleyen (henüz rezerve olmayan) toplam.</summary>
    public decimal PendingDraftQuantity { get; set; }
    /// <summary>Yeni sipariş için güvenle kullanılabilir tahmini: Available - PendingDraft.</summary>
    public decimal EffectiveAvailableQuantity { get; set; }
    public decimal MinStockLevel { get; set; }
    public bool IsLowStock { get; set; }
}
