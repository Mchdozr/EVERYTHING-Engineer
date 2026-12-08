using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Infrastructure.Services;

public class NotificationService : INotificationService
{
    private readonly INotificationRepository _repository;
    private readonly ITelegramService? _telegramService;

    public NotificationService(INotificationRepository repository, ITelegramService? telegramService = null)
    {
        _repository = repository;
        _telegramService = telegramService;
    }

    public async Task<IEnumerable<NotificationDto>> GetNotificationsAsync(int? userId, int take = 20, bool includeRead = false)
        => await GetNotificationsAsync(userId, take, includeRead, CancellationToken.None);

    public async Task<IEnumerable<NotificationDto>> GetNotificationsAsync(
        int? userId,
        int take,
        bool includeRead,
        CancellationToken cancellationToken)
    {
        var notifications = await _repository.GetUserNotificationsAsync(
            userId,
            take,
            includeRead,
            cancellationToken);
        return notifications.Select(MapToDto);
    }

    public async Task<NotificationCountDto> GetNotificationCountAsync(int? userId)
        => await GetNotificationCountAsync(userId, CancellationToken.None);

    public async Task<NotificationCountDto> GetNotificationCountAsync(
        int? userId,
        CancellationToken cancellationToken)
    {
        var unreadCount = await _repository.GetUnreadCountAsync(userId, cancellationToken);
        return new NotificationCountDto
        {
            UnreadCount = unreadCount,
            TotalCount = unreadCount
        };
    }

    public async Task<bool> MarkAsReadAsync(int id, int? userId)
    {
        return await _repository.MarkAsReadAsync(id, userId);
    }

    public async Task MarkAllAsReadAsync(int? userId)
    {
        await _repository.MarkAllAsReadAsync(userId);
    }

    public async Task CreateLowStockAlertAsync(int productId, string productName, decimal currentStock, decimal minStock, string? unitSymbol = null)
    {
        if (await _repository.HasRecentUnreadOfTypeAsync(NotificationType.LowStockAlert, "Product", productId, TimeSpan.FromHours(1)))
            return;

        var notification = Notification.CreateLowStockAlert(productId, productName, currentStock, minStock, unitSymbol);
        await _repository.AddAsync(notification);

        if (_telegramService != null)
        {
            var deficit = minStock - currentStock;
            var unit = unitSymbol ?? "adet";
            var msg = $"⚠️ *Düşük Stok Uyarısı*\n\n" +
                      $"Ürün: {productName}\n" +
                      $"Mevcut Stok: {Quantities.Format(currentStock, unit)}\n" +
                      $"Minimum Stok: {Quantities.Format(minStock, unit)}\n" +
                      $"Gereken Miktar: {Quantities.Format(deficit > 0 ? deficit : 0, unit)}";
            await _telegramService.SendNotificationToRolesAsync(
                new[] { "Admin", "SeniorWarehouse", "Warehouse" }, msg);
        }
    }

    public async Task CreateStockRestoredNotificationAsync(int productId, string productName, decimal newStock, string? unitSymbol = null)
    {
        if (await _repository.HasRecentUnreadOfTypeAsync(NotificationType.StockRestored, "Product", productId, TimeSpan.FromHours(1)))
            return;

        var notification = Notification.CreateStockRestoredNotification(productId, productName, newStock, unitSymbol);
        await _repository.AddAsync(notification);
    }

    public async Task CreateNewSalesOrderNotificationAsync(string orderNumber, string customerName, string createdByUsername)
    {
        if (await _repository.HasRecentUnreadOfTypeAsync(NotificationType.NewSalesOrder, "SalesOrder", 0, TimeSpan.FromSeconds(10)))
            return;

        var notification = Notification.CreateNewSalesOrderNotification(orderNumber, customerName, createdByUsername);
        await _repository.AddAsync(notification);

        // Telegram: yalnizca CreateDetailedSalesOrderNotificationAsync gonderir (eski kisa mesaj kaldirildi).
    }

    // GÜV-17: Telegram sunucuları yurt dışında (KVKK md. 9); mesajlarda müşteri adı/adresi yok.
    public async Task CreateDetailedSalesOrderNotificationAsync(
        string orderNumber, DateTime orderDate,
        string createdBy, IEnumerable<(string ProductName, decimal Quantity, string UnitSymbol)> items,
        bool hasDeliveryAddress)
    {
        if (_telegramService == null) return;

        var itemLines = string.Join("\n", items.Select(i => $"  • {i.ProductName} — {Quantities.Format(i.Quantity, i.UnitSymbol)}"));

        var trDate = TurkeyTime.UtcToTurkey(TurkeyTime.AssumeUtc(orderDate));

        var msg = $"📦 *Yeni Sipariş Oluşturuldu*\n\n" +
                  $"Sipariş No: {orderNumber}\n" +
                  $"Tarih: {trDate:dd.MM.yyyy HH:mm} (TR)\n" +
                  $"Oluşturan: {createdBy}\n\n" +
                  $"*Ürünler:*\n{itemLines}";

        if (hasDeliveryAddress)
            msg += "\n\n📍 Teslimat adresi siparişte kayıtlı (uygulamada görüntüleyin).";

        await _telegramService.SendNotificationToRolesAsync(
            new[] { "Admin", "SeniorSales", "Sales", "Warehouse", "SeniorWarehouse" }, msg);
    }

    public async Task CreateSystemNotificationAsync(string title, string message)
    {
        var notification = Notification.CreateSystemNotification(title, message);
        await _repository.AddAsync(notification);
    }

    public async Task CreateSalesOrderConfirmedNotificationAsync(
        string orderNumber, string confirmedByUsername)
    {
        if (_telegramService == null) return;

        var msg = $"✅ *Sipariş Onaylandı*\n\n" +
                  $"Sipariş No: {orderNumber}\n" +
                  $"Onaylayan: {confirmedByUsername}";
        await _telegramService.SendNotificationToRolesAsync(
            new[] { "Admin", "SeniorSales", "Sales", "Warehouse", "SeniorWarehouse" }, msg);
    }

    public async Task CreateFulfillmentStatusNotificationAsync(
        string orderNumber, FulfillmentStatus status, string updatedByUsername)
    {
        if (_telegramService == null) return;

        var (emoji, text) = status switch
        {
            FulfillmentStatus.Preparing => ("📦", "Hazırlanıyor"),
            FulfillmentStatus.Packed => ("📋", "Paketlendi"),
            FulfillmentStatus.Shipped => ("🚚", "Kargoda"),
            FulfillmentStatus.Delivered => ("✅", "Teslim edildi"),
            _ => ("ℹ️", status.ToString())
        };

        var msg = $"{emoji} *Sipariş Kargo Durumu*\n\n" +
                  $"Sipariş No: {orderNumber}\n" +
                  $"Durum: {text}\n" +
                  $"Güncelleyen: {updatedByUsername}";
        await _telegramService.SendNotificationToRolesAsync(
            new[] { "Admin", "Warehouse", "SeniorWarehouse", "SeniorSales" }, msg);
    }

    public async Task CreateStockMovementNotificationAsync(string productName, decimal quantity, MovementType movementType, string warehouseName, string? orderNumber = null, string? performedByUsername = null, string? unitSymbol = null)
    {
        if (_telegramService == null) return;

        var (emoji, action) = movementType switch
        {
            MovementType.In => ("📥", "Stok Girişi"),
            MovementType.Out => ("📤", "Stok Çıkışı"),
            _ => ("🔄", movementType.ToString())
        };

        var msg = $"{emoji} *{action}*\n\nÜrün: {productName}\nMiktar: {Quantities.Format(quantity, unitSymbol ?? "adet")}\nDepo: {warehouseName}";
        if (!string.IsNullOrEmpty(orderNumber))
            msg += $"\nSipariş: {orderNumber}";
        if (!string.IsNullOrWhiteSpace(performedByUsername))
            msg += $"\nİşlemi yapan: {performedByUsername}";

        await _telegramService.SendNotificationToRolesAsync(
            new[] { "Admin", "Warehouse", "SeniorWarehouse" }, msg);
    }

    private static NotificationDto MapToDto(Notification n) => new()
    {
        Id = n.Id,
        Type = n.Type,
        Title = n.Title,
        Message = n.Message,
        IsRead = n.IsRead,
        CreatedAt = n.CreatedAt,
        ReadAt = n.ReadAt,
        EntityType = n.EntityType,
        EntityId = n.EntityId,
        NavigationUrl = n.NavigationUrl
    };
}
