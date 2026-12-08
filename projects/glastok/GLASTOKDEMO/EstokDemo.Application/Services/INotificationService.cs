using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Services;

public interface INotificationService
{
    Task<IEnumerable<NotificationDto>> GetNotificationsAsync(int? userId, int take = 20, bool includeRead = false);
    Task<IEnumerable<NotificationDto>> GetNotificationsAsync(
        int? userId,
        int take,
        bool includeRead,
        CancellationToken cancellationToken);
    Task<NotificationCountDto> GetNotificationCountAsync(int? userId);
    Task<NotificationCountDto> GetNotificationCountAsync(
        int? userId,
        CancellationToken cancellationToken);
    /// <summary>
    /// Returns true if notification was marked as read, false if not found or not accessible by user.
    /// </summary>
    Task<bool> MarkAsReadAsync(int id, int? userId);
    Task MarkAllAsReadAsync(int? userId);
    Task CreateLowStockAlertAsync(int productId, string productName, decimal currentStock, decimal minStock, string? unitSymbol = null);
    Task CreateStockRestoredNotificationAsync(int productId, string productName, decimal newStock, string? unitSymbol = null);
    Task CreateNewSalesOrderNotificationAsync(string orderNumber, string customerName, string createdByUsername);
    // GÜV-17: Telegram (yurt dışı sunucu) mesajları müşteri kişisel verisi (ad, adres) içermez;
    // ayrıntı uygulamada sipariş numarasıyla görülür.
    Task CreateDetailedSalesOrderNotificationAsync(
        string orderNumber, DateTime orderDate,
        string createdBy, IEnumerable<(string ProductName, decimal Quantity, string UnitSymbol)> items,
        bool hasDeliveryAddress);
    Task CreateSystemNotificationAsync(string title, string message);
    Task CreateFulfillmentStatusNotificationAsync(
        string orderNumber, FulfillmentStatus status, string updatedByUsername);
    Task CreateSalesOrderConfirmedNotificationAsync(
        string orderNumber, string confirmedByUsername);
    Task CreateStockMovementNotificationAsync(string productName, decimal quantity, MovementType movementType, string warehouseName, string? orderNumber = null, string? performedByUsername = null, string? unitSymbol = null);
}
