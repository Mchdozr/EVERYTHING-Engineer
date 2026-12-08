using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// Tests to verify refresh token mechanism is properly integrated
/// </summary>
public class RefreshTokenIntegrationTests
{
    [Fact]
    public void AuthController_ShouldHave_RefreshEndpoint()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return; // Skip if file doesn't exist
        }

        var content = File.ReadAllText(controllerPath);

        // Assert
        Assert.Contains("[HttpPost(\"refresh\")]", content);
        Assert.Contains("RefreshToken", content);
        Assert.Contains("IRefreshTokenRepository", content);
    }

    [Fact]
    public void RefreshToken_Entity_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var entityPath = Path.Combine(projectRoot, "EstokDemo.Core", "Entities", "RefreshToken.cs");

        // Assert
        Assert.True(File.Exists(entityPath), "RefreshToken.cs entity should exist");

        var content = File.ReadAllText(entityPath);
        Assert.Contains("public class RefreshToken", content);
        Assert.Contains("ExpiresAt", content);
        Assert.Contains("RevokedAt", content);
        Assert.Contains("IsActive", content);
    }

    [Fact]
    public void RefreshTokenRepository_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var repoPath = Path.Combine(projectRoot, "EstokDemo.Infrastructure", "Repositories", "RefreshTokenRepository.cs");

        // Assert
        Assert.True(File.Exists(repoPath), "RefreshTokenRepository.cs should exist");

        var content = File.ReadAllText(repoPath);
        Assert.Contains("IRefreshTokenRepository", content);
        Assert.Contains("GetByTokenAsync", content);
        Assert.Contains("RevokeAllByUserIdAsync", content);
    }

    [Fact]
    public void RefreshTokenConfiguration_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var configPath = Path.Combine(projectRoot, "EstokDemo.Infrastructure", "Configurations", "RefreshTokenConfiguration.cs");

        // Assert
        Assert.True(File.Exists(configPath), "RefreshTokenConfiguration.cs should exist");

        var content = File.ReadAllText(configPath);
        Assert.Contains("RefreshTokens", content); // Table name
        Assert.Contains("HasIndex", content); // Should have indexes
    }

    [Fact]
    public void RefreshTokenRepository_ShouldBeRegistered_InProgramCs()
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
        Assert.Contains("IRefreshTokenRepository", content);
        Assert.Contains("RefreshTokenRepository", content);
    }

    [Fact]
    public void LoginResponse_ShouldInclude_RefreshToken()
    {
        // Arrange - LoginResponse is defined in the Shared project
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        if (!File.Exists(dtoPath))
        {
            return;
        }

        var content = File.ReadAllText(dtoPath);

        // Assert - LoginResponse should have RefreshToken property
        Assert.Contains("public class LoginResponse", content);
        Assert.Contains("RefreshToken", content);
    }

    [Fact]
    public void Logout_ShouldRevoke_RefreshTokens()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert - Logout should revoke refresh tokens
        Assert.Contains("RevokeAllByUserIdAsync", content);
        Assert.Contains("glasstock-refresh-token", content);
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
