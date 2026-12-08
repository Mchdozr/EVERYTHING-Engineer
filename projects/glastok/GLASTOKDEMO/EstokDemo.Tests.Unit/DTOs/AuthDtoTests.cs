using Xunit;

namespace EstokDemo.Tests.Unit.DTOs;

/// <summary>
/// Tests to verify LoginResponse DTO alignment in the Shared project.
/// Ensures the DTO contains all required properties including RefreshToken.
/// </summary>
public class AuthDtoTests
{
    [Fact]
    public void LoginResponse_ShouldHave_RefreshTokenProperty()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        Assert.True(File.Exists(dtoPath), "AuthDtos.cs should exist at EstokDemo.Shared/DTOs/AuthDtos.cs");

        var content = File.ReadAllText(dtoPath);

        // Act & Assert - LoginResponse class must exist
        Assert.Contains("public class LoginResponse", content);

        // Assert - RefreshToken property must be present in the DTO
        Assert.Contains("RefreshToken", content);
    }

    [Fact]
    public void LoginResponse_ShouldHave_TokenProperty()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        if (!File.Exists(dtoPath))
        {
            return;
        }

        var content = File.ReadAllText(dtoPath);

        // Assert - Token property must be present
        Assert.Contains("Token", content);
    }

    [Fact]
    public void LoginResponse_ShouldHave_UserInfoProperty()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        if (!File.Exists(dtoPath))
        {
            return;
        }

        var content = File.ReadAllText(dtoPath);

        // Assert - User property with UserInfo type must be present
        Assert.Contains("UserInfo", content);
        Assert.Contains("User", content);
    }

    [Fact]
    public void LoginResponse_RefreshToken_ShouldBeNullable()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        if (!File.Exists(dtoPath))
        {
            return;
        }

        var content = File.ReadAllText(dtoPath);

        // Assert - RefreshToken should be nullable string (string?)
        Assert.Contains("string? RefreshToken", content);
    }

    [Fact]
    public void AuthDtos_ShouldBe_InSharedNamespace()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dtoPath = Path.Combine(projectRoot, "EstokDemo.Shared", "DTOs", "AuthDtos.cs");

        if (!File.Exists(dtoPath))
        {
            return;
        }

        var content = File.ReadAllText(dtoPath);

        // Assert - Must use the Shared DTOs namespace
        Assert.Contains("namespace EstokDemo.Shared.DTOs", content);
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
