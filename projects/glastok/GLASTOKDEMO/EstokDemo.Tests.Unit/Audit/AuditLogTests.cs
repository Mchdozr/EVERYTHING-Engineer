using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Audit;

public class AuditLogTests
{
    [Fact]
    public void CreateDeleteLog_ShouldCreateCorrectAuditLog()
    {
        // Arrange
        var entityType = "Product";
        var entityId = 123;
        var entityDescription = "Test Product";
        var username = "admin";
        var userId = 1;
        var ipAddress = "192.168.1.1";
        var reason = "No longer needed";

        // Act
        var auditLog = AuditLog.CreateDeleteLog(
            entityType,
            entityId,
            entityDescription,
            username,
            userId,
            ipAddress,
            reason);

        // Assert
        Assert.Equal(AuditActionType.Delete, auditLog.ActionType);
        Assert.Equal(entityType, auditLog.EntityType);
        Assert.Equal(entityId, auditLog.EntityId);
        Assert.Equal(entityDescription, auditLog.EntityDescription);
        Assert.Equal(username, auditLog.Username);
        Assert.Equal(userId, auditLog.UserId);
        Assert.Equal(ipAddress, auditLog.IpAddress);
        Assert.Equal(reason, auditLog.Reason);
        Assert.True(auditLog.Timestamp <= DateTime.UtcNow);
        Assert.True(auditLog.Timestamp > DateTime.UtcNow.AddSeconds(-1));
    }

    [Fact]
    public void CreateImportLog_ShouldCreateCorrectAuditLog()
    {
        // Arrange
        var username = "admin";
        var userId = 1;
        var ipAddress = "192.168.1.1";
        var itemCount = 50;
        var details = "Imported from external source";

        // Act
        var auditLog = AuditLog.CreateImportLog(
            username,
            userId,
            ipAddress,
            itemCount,
            details);

        // Assert
        Assert.Equal(AuditActionType.Import, auditLog.ActionType);
        Assert.Equal("Product", auditLog.EntityType);
        Assert.Contains(itemCount.ToString(), auditLog.EntityDescription);
        Assert.Equal(username, auditLog.Username);
        Assert.Equal(userId, auditLog.UserId);
        Assert.Equal(ipAddress, auditLog.IpAddress);
        Assert.Equal(details, auditLog.Details);
    }

    [Theory]
    [InlineData(AuditActionType.Create)]
    [InlineData(AuditActionType.Update)]
    [InlineData(AuditActionType.Delete)]
    [InlineData(AuditActionType.Login)]
    [InlineData(AuditActionType.Logout)]
    [InlineData(AuditActionType.FailedLogin)]
    [InlineData(AuditActionType.Import)]
    public void AuditActionType_ShouldHaveAllExpectedValues(AuditActionType actionType)
    {
        // Assert - just verify the enum values exist
        Assert.True(Enum.IsDefined(typeof(AuditActionType), actionType));
    }

    [Fact]
    public void AuditLog_ShouldInitializeWithDefaultValues()
    {
        // Act
        var auditLog = new AuditLog();

        // Assert
        Assert.Equal(0, auditLog.Id);
        Assert.Equal(string.Empty, auditLog.EntityType);
        Assert.Equal(string.Empty, auditLog.Username);
        Assert.Null(auditLog.EntityId);
        Assert.Null(auditLog.EntityDescription);
        Assert.Null(auditLog.UserId);
        Assert.Null(auditLog.IpAddress);
        Assert.Null(auditLog.Reason);
        Assert.Null(auditLog.Details);
        Assert.True(auditLog.Timestamp <= DateTime.UtcNow);
    }
}
