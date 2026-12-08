using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IAuditLogRepository
{
    Task<AuditLog> AddAsync(AuditLog auditLog);
    Task<IEnumerable<AuditLog>> GetByEntityAsync(string entityType, int entityId);
    Task<IEnumerable<AuditLog>> GetByUserAsync(string username, DateTime? fromDate = null, DateTime? toDate = null);
    Task<IEnumerable<AuditLog>> GetRecentAsync(int count = 100);
    Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        AuditActionType? actionType = null,
        string? entityType = null,
        string? username = null,
        DateTime? fromDate = null,
        DateTime? toDate = null);
}
