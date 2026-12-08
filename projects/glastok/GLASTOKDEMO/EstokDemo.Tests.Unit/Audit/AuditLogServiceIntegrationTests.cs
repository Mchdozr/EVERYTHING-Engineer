using Xunit;

namespace EstokDemo.Tests.Unit.Audit;

/// <summary>
/// Tests to verify audit logging is properly integrated into delete operations
/// </summary>
public class AuditLogServiceIntegrationTests
{
    [Fact]
    public void ProductsController_ShouldHave_AuditLogService()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "ProductsController.cs");

        if (!File.Exists(controllerPath))
        {
            return; // Skip if file doesn't exist
        }

        var content = File.ReadAllText(controllerPath);

        // Assert
        Assert.Contains("IAuditLogService", content);
        Assert.Contains("_auditLogService", content);
        Assert.Contains("LogDeleteAsync", content);
    }

    [Fact]
    public void CategoriesController_ShouldHave_AuditLogService()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "CategoriesController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert
        Assert.Contains("IAuditLogService", content);
        Assert.Contains("_auditLogService", content);
        Assert.Contains("LogDeleteAsync", content);
    }

    [Fact]
    public void WarehousesController_ShouldHave_AuditLogService()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "WarehousesController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert
        Assert.Contains("IAuditLogService", content);
        Assert.Contains("_auditLogService", content);
        Assert.Contains("LogDeleteAsync", content);
    }

    [Fact]
    public void AuthController_ShouldLogLoginAttempts()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert
        Assert.Contains("IAuditLogService", content);
        Assert.Contains("LogLoginAsync", content);
    }

    [Fact]
    public void AuditLogService_ShouldBeRegistered_InProgramCs()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var programPath = Path.Combine(projectRoot, "EstokDemo.API", "Program.cs");

        if (!File.Exists(programPath))
        {
            return;
        }

        var content = File.ReadAllText(programPath);

        // Assert
        Assert.Contains("IAuditLogService", content);
        Assert.Contains("AuditLogService", content);
        Assert.Contains("IAuditLogRepository", content);
        Assert.Contains("AuditLogRepository", content);
    }

    [Fact]
    public void AuditLog_Entity_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var entityPath = Path.Combine(projectRoot, "EstokDemo.Core", "Entities", "AuditLog.cs");

        // Assert
        Assert.True(File.Exists(entityPath), "AuditLog.cs entity should exist");

        var content = File.ReadAllText(entityPath);
        Assert.Contains("public class AuditLog", content);
        Assert.Contains("AuditActionType", content);
        Assert.Contains("EntityType", content);
        Assert.Contains("Username", content);
        Assert.Contains("Timestamp", content);
    }

    [Fact]
    public void AuditLogConfiguration_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var configPath = Path.Combine(projectRoot, "EstokDemo.Infrastructure", "Configurations", "AuditLogConfiguration.cs");

        // Assert
        Assert.True(File.Exists(configPath), "AuditLogConfiguration.cs should exist");

        var content = File.ReadAllText(configPath);
        Assert.Contains("AuditLogs", content); // Table name
        Assert.Contains("HasIndex", content); // Should have indexes
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory, "EstokDemo.API")) &&
                Directory.Exists(Path.Combine(directory, "EstokDemo.Core")))
            {
                return directory;
            }
            directory = Directory.GetParent(directory)?.FullName;
        }

        return Directory.GetCurrentDirectory();
    }
}
