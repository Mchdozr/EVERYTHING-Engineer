namespace EstokDemo.Core.Entities;

/// <summary>
/// Audit log action types
/// </summary>
public enum AuditActionType
{
    Create = 1,
    Update = 2,
    Delete = 3,
    Login = 4,
    Logout = 5,
    FailedLogin = 6,
    Import = 7,
    /// <summary>Kişisel veri dışa aktarma (KVKK md. 11 başvurusu).</summary>
    Export = 8
}

/// <summary>
/// Audit log entry for tracking admin actions
/// </summary>
public class AuditLog
{
    public int Id { get; set; }

    /// <summary>
    /// The type of action performed
    /// </summary>
    public AuditActionType ActionType { get; set; }

    /// <summary>
    /// The entity type that was affected (e.g., "Product", "Category", "Warehouse")
    /// </summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the affected entity
    /// </summary>
    public int? EntityId { get; set; }

    /// <summary>
    /// Human-readable description of the entity (e.g., product name)
    /// </summary>
    public string? EntityDescription { get; set; }

    /// <summary>
    /// The user who performed the action
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// User ID if available
    /// </summary>
    public int? UserId { get; set; }

    /// <summary>
    /// IP address of the request
    /// </summary>
    public string? IpAddress { get; set; }

    /// <summary>
    /// Optional reason provided for the action
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>
    /// Additional details in JSON format
    /// </summary>
    public string? Details { get; set; }

    /// <summary>
    /// Timestamp of when the action occurred
    /// </summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    // Factory methods for common audit log entries
    public static AuditLog CreateDeleteLog(
        string entityType,
        int entityId,
        string? entityDescription,
        string username,
        int? userId,
        string? ipAddress,
        string? reason)
    {
        return new AuditLog
        {
            ActionType = AuditActionType.Delete,
            EntityType = entityType,
            EntityId = entityId,
            EntityDescription = entityDescription,
            Username = username,
            UserId = userId,
            IpAddress = ipAddress,
            Reason = reason,
            Timestamp = DateTime.UtcNow
        };
    }

    public static AuditLog CreateImportLog(
        string username,
        int? userId,
        string? ipAddress,
        int itemCount,
        string? details)
    {
        return new AuditLog
        {
            ActionType = AuditActionType.Import,
            EntityType = "Product",
            EntityDescription = $"Imported {itemCount} products",
            Username = username,
            UserId = userId,
            IpAddress = ipAddress,
            Details = details,
            Timestamp = DateTime.UtcNow
        };
    }
}
