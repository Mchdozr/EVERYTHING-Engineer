using EstokDemo.Core.Enums;

namespace EstokDemo.Core.Entities;

public class Notification
{
    public int Id { get; set; }

    /// <summary>
    /// Target user ID. Null means broadcast to all users.
    /// </summary>
    public int? UserId { get; set; }

    public NotificationType Type { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public bool IsRead { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ReadAt { get; set; }

    /// <summary>
    /// Related entity type (e.g., "Product", "StockMovement")
    /// </summary>
    public string? EntityType { get; set; }

    /// <summary>
    /// Related entity ID for navigation
    /// </summary>
    public int? EntityId { get; set; }

    /// <summary>
    /// Direct navigation URL
    /// </summary>
    public string? NavigationUrl { get; set; }

    // Navigation property
    public User? User { get; set; }

    // Factory methods
    public static Notification CreateLowStockAlert(int productId, string productName, decimal currentStock, decimal minStock, string? unitSymbol = null)
    {
        return new Notification
        {
            Type = NotificationType.LowStockAlert,
            Title = "Dusuk Stok Uyarisi",
            Message = $"{productName} urununun stogu kritik seviyede: {Quantities.Format(currentStock, unitSymbol ?? "adet")} (Min: {Quantities.Format(minStock)})",
            EntityType = "Product",
            EntityId = productId,
            NavigationUrl = "/reports/stock?tab=low"
        };
    }

    public static Notification CreateStockRestoredNotification(int productId, string productName, decimal newStock, string? unitSymbol = null)
    {
        return new Notification
        {
            Type = NotificationType.StockRestored,
            Title = "Stok Yenilendi",
            Message = $"{productName} urununun stogu normale dondu: {Quantities.Format(newStock, unitSymbol ?? "adet")}",
            EntityType = "Product",
            EntityId = productId,
            NavigationUrl = "/stock-movements"
        };
    }

    public static Notification CreateLargeMovementNotification(int movementId, string productName, int quantity, string movementType)
    {
        return new Notification
        {
            Type = NotificationType.LargeStockMovement,
            Title = "Buyuk Stok Hareketi",
            Message = $"{productName}: {quantity} adet {movementType}",
            EntityType = "StockMovement",
            EntityId = movementId,
            NavigationUrl = "/stock-movements"
        };
    }

    public static Notification CreateNewSalesOrderNotification(string orderNumber, string customerName, string createdByUsername)
    {
        return new Notification
        {
            Type = NotificationType.NewSalesOrder,
            Title = "Yeni Siparis",
            Message = $"Yeni siparis olusturuldu: {orderNumber} - {customerName} (Olusturan: {createdByUsername})",
            EntityType = "SalesOrder",
            NavigationUrl = "/sales-orders"
        };
    }

    public static Notification CreateSystemNotification(string title, string message)
    {
        return new Notification
        {
            Type = NotificationType.SystemNotification,
            Title = title,
            Message = message
        };
    }
}
