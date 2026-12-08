using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using System.Security.Claims;

namespace EstokDemo.API.Services;

public class AuditLogService : IAuditLogService
{
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(
        IAuditLogRepository auditLogRepository,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuditLogService> logger)
    {
        _auditLogRepository = auditLogRepository;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    private (string Username, int? UserId) GetCurrentUser()
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
            return ("anonymous", null);

        var username = user.FindFirstValue(ClaimTypes.Name)
            ?? user.FindFirstValue("unique_name")
            ?? "unknown";

        var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("nameid");

        int? userId = null;
        if (int.TryParse(userIdClaim, out var parsedUserId))
            userId = parsedUserId;

        return (username, userId);
    }

    private string? GetClientIpAddress()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext == null) return null;

        // GUVENLIK: Audit log icin X-Forwarded-For header'ina guvenmiyoruz — saldirgan
        // istedigi IP'yi enjekte ederek log'u kirletebilir. Eger uygulama bir reverse proxy
        // arkasindaysa, ASP.NET Core'un ForwardedHeaders middleware'i RemoteIpAddress'i
        // dogru sekilde gunceller; o zaman da bu degisken hala dogru olur.
        return httpContext.Connection.RemoteIpAddress?.ToString();
    }

    public async Task LogDeleteAsync(
        string entityType,
        int entityId,
        string? entityDescription,
        string? reason = null)
    {
        try
        {
            var (username, userId) = GetCurrentUser();
            var ipAddress = GetClientIpAddress();

            var auditLog = AuditLog.CreateDeleteLog(
                entityType,
                entityId,
                entityDescription,
                username,
                userId,
                ipAddress,
                reason);

            await _auditLogRepository.AddAsync(auditLog);

            // PII: AuditLog DB tablosu authoritative — ILogger'a duplicate (Username+IP) PII'i
            // shipping yapmiyoruz. KVKK silme talebinde tek sink yonetmek yeterli kalsin.
            _logger.LogDebug(
                "Audit (DB): {ActionType} - {EntityType} ID:{EntityId}",
                AuditActionType.Delete, entityType, entityId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // OCE'i yutma — caller cancellation'ini bozulmus audit hatasi olarak loglamayalim.
            _logger.LogError(ex, "Failed to create audit log for delete action");
            // Don't throw - audit logging should not break the main operation
        }
    }

    public async Task LogCreateAsync(
        string entityType,
        int entityId,
        string? entityDescription)
    {
        try
        {
            var (username, userId) = GetCurrentUser();
            var ipAddress = GetClientIpAddress();

            var auditLog = new AuditLog
            {
                ActionType = AuditActionType.Create,
                EntityType = entityType,
                EntityId = entityId,
                EntityDescription = entityDescription,
                Username = username,
                UserId = userId,
                IpAddress = ipAddress,
                Timestamp = DateTime.UtcNow
            };

            await _auditLogRepository.AddAsync(auditLog);

            // PII: Username+IP'i ILogger'a duplicate etmiyoruz, sadece DB'ye yaziyoruz.
            _logger.LogDebug(
                "Audit (DB): {ActionType} - {EntityType} ID:{EntityId}",
                AuditActionType.Create, entityType, entityId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create audit log for create action");
        }
    }

    public async Task LogUpdateAsync(
        string entityType,
        int entityId,
        string? entityDescription,
        string? details = null)
    {
        try
        {
            var (username, userId) = GetCurrentUser();
            var ipAddress = GetClientIpAddress();

            var auditLog = new AuditLog
            {
                ActionType = AuditActionType.Update,
                EntityType = entityType,
                EntityId = entityId,
                EntityDescription = entityDescription,
                Username = username,
                UserId = userId,
                IpAddress = ipAddress,
                Details = details,
                Timestamp = DateTime.UtcNow
            };

            await _auditLogRepository.AddAsync(auditLog);

            // PII: Username+IP+Details (free-form, eski username icerebilir) ILogger'a
            // duplicate edilmiyor. Audit DB tablosunda zaten saklaniyor.
            _logger.LogDebug(
                "Audit (DB): {ActionType} - {EntityType} ID:{EntityId}",
                AuditActionType.Update, entityType, entityId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create audit log for update action");
        }
    }

    public async Task LogImportAsync(int itemCount, string? details = null)
    {
        try
        {
            var (username, userId) = GetCurrentUser();
            var ipAddress = GetClientIpAddress();

            var auditLog = AuditLog.CreateImportLog(username, userId, ipAddress, itemCount, details);
            await _auditLogRepository.AddAsync(auditLog);

            // PII: Username+IP'i ILogger'a yazmiyoruz; itemCount aggregate guvenli.
            _logger.LogDebug(
                "Audit (DB): {ActionType} - Imported {ItemCount} products",
                AuditActionType.Import, itemCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create audit log for import action");
        }
    }

    public async Task LogLoginAsync(string username, bool success)
    {
        try
        {
            var ipAddress = GetClientIpAddress();

            var auditLog = new AuditLog
            {
                ActionType = success ? AuditActionType.Login : AuditActionType.FailedLogin,
                EntityType = "User",
                EntityDescription = username,
                Username = username,
                IpAddress = ipAddress,
                Timestamp = DateTime.UtcNow
            };

            await _auditLogRepository.AddAsync(auditLog);

            // PII: Login event'inde anonim girdiyi (username e-mail/full-name olabilir)
            // ILogger'a yazmiyoruz — AuditLog DB tablosu authoritative. Failed login'i
            // success bayragiyla aggregate olarak loguyoruz, ham username yok.
            if (success)
            {
                _logger.LogDebug("Audit (DB): Login success");
            }
            else
            {
                _logger.LogWarning("Audit (DB): FailedLogin recorded");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create audit log for login action");
        }
    }

    public async Task LogLogoutAsync(string username)
    {
        try
        {
            var ipAddress = GetClientIpAddress();

            var auditLog = new AuditLog
            {
                ActionType = AuditActionType.Logout,
                EntityType = "User",
                EntityDescription = username,
                Username = username,
                IpAddress = ipAddress,
                Timestamp = DateTime.UtcNow
            };

            await _auditLogRepository.AddAsync(auditLog);
            // PII: Username+IP'i ILogger'a yazmiyoruz; AuditLog DB'sinde mevcut.
            _logger.LogDebug("Audit (DB): Logout recorded");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create audit log for logout action");
        }
    }

    public async Task<IEnumerable<AuditLog>> GetRecentLogsAsync(int count = 100)
    {
        return await _auditLogRepository.GetRecentAsync(count);
    }

    public async Task<IEnumerable<AuditLog>> GetEntityLogsAsync(string entityType, int entityId)
    {
        return await _auditLogRepository.GetByEntityAsync(entityType, entityId);
    }
}
