using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class AuditLogRepository : IAuditLogRepository
{
    private readonly ApplicationDbContext _context;

    public AuditLogRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<AuditLog> AddAsync(AuditLog auditLog)
    {
        // Atomicity-fix: When the caller has an enclosing transaction (UoW.BeginTransactionAsync
        // or any open Database.CurrentTransaction), defer SaveChanges to the UoW commit so the
        // audit row shares the same atomicity unit as the business mutation it is auditing.
        // For legacy callers that have no enclosing transaction (controllers that emit a
        // SaveChanges before LogX), fall back to an auto-commit SaveChanges so the audit row
        // is not silently lost. New code paths SHOULD wrap mutation+audit in a transaction.
        _context.AuditLogs.Add(auditLog);
        if (_context.Database.CurrentTransaction == null)
        {
            await _context.SaveChangesAsync();
        }
        return auditLog;
    }

    public async Task<IEnumerable<AuditLog>> GetByEntityAsync(string entityType, int entityId)
    {
        return await _context.AuditLogs
            .Where(a => a.EntityType == entityType && a.EntityId == entityId)
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync();
    }

    public async Task<IEnumerable<AuditLog>> GetByUserAsync(string username, DateTime? fromDate = null, DateTime? toDate = null)
    {
        var query = _context.AuditLogs
            .Where(a => a.Username == username);

        if (fromDate.HasValue)
            query = query.Where(a => a.Timestamp >= fromDate.Value);

        if (toDate.HasValue)
            query = query.Where(a => a.Timestamp <= toDate.Value);

        return await query
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync();
    }

    public async Task<IEnumerable<AuditLog>> GetRecentAsync(int count = 100)
    {
        return await _context.AuditLogs
            .OrderByDescending(a => a.Timestamp)
            .Take(count)
            .ToListAsync();
    }

    public async Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        AuditActionType? actionType = null,
        string? entityType = null,
        string? username = null,
        DateTime? fromDate = null,
        DateTime? toDate = null)
    {
        var query = _context.AuditLogs.AsQueryable();

        // Defense-in-depth: cap user-controlled filter inputs before EF parameter binding
        if (!string.IsNullOrEmpty(entityType) && entityType.Length > 100)
            entityType = entityType.Substring(0, 100);
        if (!string.IsNullOrEmpty(username) && username.Length > 50)
            username = username.Substring(0, 50);

        if (actionType.HasValue)
            query = query.Where(a => a.ActionType == actionType.Value);

        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(a => a.EntityType == entityType);

        if (!string.IsNullOrWhiteSpace(username))
            query = query.Where(a => a.Username == username);

        if (fromDate.HasValue)
            query = query.Where(a => a.Timestamp >= fromDate.Value);

        if (toDate.HasValue)
            query = query.Where(a => a.Timestamp <= toDate.Value);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.Timestamp)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }
}
