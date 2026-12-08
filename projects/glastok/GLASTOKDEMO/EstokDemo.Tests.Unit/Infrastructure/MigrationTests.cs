using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

/// <summary>
/// Tests to verify the AddMissingSchemaElements migration file exists
/// and contains all expected schema changes.
/// </summary>
public class MigrationTests
{
    private const string MigrationFileName = "20251220230000_AddMissingSchemaElements.cs";

    [Fact]
    public void Program_ShouldEnsure_AuthTables_WhenAutoMigrationDisabled()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var programPath = Path.Combine(projectRoot, "EstokDemo.API", "Program.cs");

        Assert.True(File.Exists(programPath), "Program.cs should exist");

        var content = File.ReadAllText(programPath);

        // Assert
        Assert.Contains("OBJECT_ID(N'[dbo].[AuditLogs]', N'U') IS NULL", content);
        Assert.Contains("OBJECT_ID(N'[dbo].[RefreshTokens]', N'U') IS NULL", content);
        Assert.Contains("IX_RefreshTokens_Token", content);
    }

    [Fact]
    public void Migration_AddMissingSchemaElements_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var migrationPath = Path.Combine(projectRoot, "EstokDemo.Infrastructure", "Migrations", MigrationFileName);

        // Assert
        Assert.True(File.Exists(migrationPath),
            $"Migration file {MigrationFileName} should exist at EstokDemo.Infrastructure/Migrations/");
    }

    [Fact]
    public void Migration_ShouldContain_UpdatedAtColumn_ForCategories()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - UpdatedAt column added to Categories table
        Assert.Contains("\"UpdatedAt\"", content);
        Assert.Contains("table: \"Categories\"", content);
    }

    [Fact]
    public void Migration_ShouldContain_UpdatedAtColumn_ForUsers()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - UpdatedAt column added to Users table
        Assert.Contains("\"UpdatedAt\"", content);
        Assert.Contains("table: \"Users\"", content);
    }

    [Fact]
    public void Migration_ShouldCreate_AuditLogsTable()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - AuditLogs table creation with expected columns
        Assert.Contains("name: \"AuditLogs\"", content);
        Assert.Contains("ActionType", content);
        Assert.Contains("EntityType", content);
        Assert.Contains("EntityId", content);
        Assert.Contains("Username", content);
        Assert.Contains("Timestamp", content);
        Assert.Contains("IpAddress", content);
    }

    [Fact]
    public void Migration_ShouldCreate_RefreshTokensTable()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - RefreshTokens table creation with expected columns
        Assert.Contains("name: \"RefreshTokens\"", content);
        Assert.Contains("Token", content);
        Assert.Contains("UserId", content);
        Assert.Contains("ExpiresAt", content);
        Assert.Contains("RevokedAt", content);
        Assert.Contains("ReplacedByToken", content);
        Assert.Contains("CreatedByIp", content);
        Assert.Contains("RevokedByIp", content);
    }

    [Fact]
    public void Migration_ShouldAdd_RowVersionColumns()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - RowVersion columns added for concurrency
        Assert.Contains("\"RowVersion\"", content);
        Assert.Contains("table: \"Products\"", content);
        Assert.Contains("table: \"StockLevels\"", content);
        Assert.Contains("rowversion", content);
    }

    [Fact]
    public void Migration_ShouldAdd_DestinationWarehouseId()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - DestinationWarehouseId added to StockMovements
        Assert.Contains("\"DestinationWarehouseId\"", content);
        Assert.Contains("table: \"StockMovements\"", content);
    }

    [Fact]
    public void Migration_ShouldCreate_Indexes_ForAuditLogs()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - AuditLogs indexes
        Assert.Contains("IX_AuditLogs_Timestamp", content);
        Assert.Contains("IX_AuditLogs_Username", content);
        Assert.Contains("IX_AuditLogs_Entity", content);
        Assert.Contains("IX_AuditLogs_ActionType", content);
    }

    [Fact]
    public void Migration_ShouldCreate_Indexes_ForRefreshTokens()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - RefreshTokens indexes
        Assert.Contains("IX_RefreshTokens_Token", content);
        Assert.Contains("IX_RefreshTokens_UserId", content);
        Assert.Contains("IX_RefreshTokens_ExpiresAt", content);
    }

    [Fact]
    public void Migration_ShouldHave_DownMethod_WithRollback()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - Down method should drop the tables it created
        Assert.Contains("protected override void Down", content);
        Assert.Contains("DropTable", content);
    }

    [Fact]
    public void Migration_ShouldAdd_ForeignKey_ForDestinationWarehouse()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - Foreign key from StockMovements.DestinationWarehouseId to Warehouses
        Assert.Contains("FK_StockMovements_Warehouses_DestinationWarehouseId", content);
    }

    [Fact]
    public void Migration_ShouldAdd_ForeignKey_ForRefreshTokens_Users()
    {
        // Arrange
        var content = ReadMigrationContent();
        if (content == null) return;

        // Assert - Foreign key from RefreshTokens.UserId to Users
        Assert.Contains("FK_RefreshTokens_Users_UserId", content);
    }

    private string? ReadMigrationContent()
    {
        var projectRoot = FindProjectRoot();
        var migrationPath = Path.Combine(projectRoot, "EstokDemo.Infrastructure", "Migrations", MigrationFileName);

        if (!File.Exists(migrationPath))
        {
            return null;
        }

        return File.ReadAllText(migrationPath);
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
