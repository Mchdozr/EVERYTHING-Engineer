using EstokDemo.API.Security;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notificationService;
    private readonly ILogger<NotificationsController> _logger;

    public NotificationsController(
        INotificationService notificationService,
        ILogger<NotificationsController> logger)
    {
        _notificationService = notificationService;
        _logger = logger;
    }

    private int? GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(userIdClaim, out var userId) ? userId : null;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<NotificationDto>>> GetNotifications(
        [FromQuery] int take = 20,
        [FromQuery] bool includeRead = false,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewNotifications))
            return Forbid();

        if (take < 1 || take > 100) take = 20;

        try
        {
            var userId = GetCurrentUserId();
            var notifications = await _notificationService.GetNotificationsAsync(
                userId,
                take,
                includeRead,
                cancellationToken);
            return Ok(notifications);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Failed to get notifications");
            return StatusCode(500, "Bildirimler alınırken hata oluştu.");
        }
    }

    [HttpGet("count")]
    public async Task<ActionResult<NotificationCountDto>> GetNotificationCount(
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewNotifications))
            return Forbid();

        try
        {
            var userId = GetCurrentUserId();
            var count = await _notificationService.GetNotificationCountAsync(
                userId,
                cancellationToken);
            return Ok(count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Failed to get notification count");
            return StatusCode(500, "Bildirim sayısı alınırken hata oluştu.");
        }
    }

    [HttpPut("{id}/read")]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        if (!User.HasPermission(p => p.CanViewNotifications))
            return Forbid();

        try
        {
            // Sahiplik kontrolü repository'de yapılıyor: kullanıcı sadece kendi
            // veya broadcast bildirimlerini okundu işaretleyebilir.
            var marked = await _notificationService.MarkAsReadAsync(id, GetCurrentUserId());
            if (!marked) return NotFound();
            return NoContent();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Failed to mark notification as read. Id: {Id}", id);
            return StatusCode(500, "Bildirim okundu olarak işaretlenemedi.");
        }
    }

    [HttpPut("mark-all-read")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        if (!User.HasPermission(p => p.CanViewNotifications))
            return Forbid();

        try
        {
            var userId = GetCurrentUserId();
            await _notificationService.MarkAllAsReadAsync(userId);
            return NoContent();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Failed to mark all notifications as read");
            return StatusCode(500, "Bildirimler okundu olarak işaretlenemedi.");
        }
    }
}
