using EstokDemo.Core.Entities;

namespace EstokDemo.Application.Services;

public interface IAuditLogService
{
    /// <summary>
    /// Logs a delete action for an entity
    /// </summary>
    Task LogDeleteAsync(
        string entityType,
        int entityId,
        string? entityDescription,
        string? reason = null);

    /// <summary>
    /// Logs a create action for an entity
    /// </summary>
    Task LogCreateAsync(
        string entityType,
        int entityId,
        string? entityDescription);

    /// <summary>
    /// Logs an update action for an entity
    /// </summary>
    Task LogUpdateAsync(
        string entityType,
        int entityId,
        string? entityDescription,
        string? details = null);

    /// <summary>
    /// Logs a bulk import action
    /// </summary>
    Task LogImportAsync(int itemCount, string? details = null);

    /// <summary>
    /// Logs a login attempt
    /// </summary>
    Task LogLoginAsync(string username, bool success);

    /// <summary>
    /// Logs a logout action
    /// </summary>
    Task LogLogoutAsync(string username);

    /// <summary>
    /// Gets recent audit logs
    /// </summary>
    Task<IEnumerable<AuditLog>> GetRecentLogsAsync(int count = 100);

    /// <summary>
    /// Gets audit logs for a specific entity
    /// </summary>
    Task<IEnumerable<AuditLog>> GetEntityLogsAsync(string entityType, int entityId);
}
