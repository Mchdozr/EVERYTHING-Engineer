using Xunit;

namespace EstokDemo.Tests.Unit.Controllers;

/// <summary>
/// Tests to verify AuthController uses Shared DTOs and does NOT define
/// its own LoginResponse or LoginUserInfo classes.
/// </summary>
public class AuthControllerDtoTests
{
    [Fact]
    public void AuthController_ShouldImport_SharedDTOs()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        Assert.True(File.Exists(controllerPath), "AuthController.cs should exist");

        var content = File.ReadAllText(controllerPath);

        // Assert - Must import Shared DTOs namespace
        Assert.Contains("using EstokDemo.Shared.DTOs;", content);
    }

    [Fact]
    public void AuthController_ShouldNotDefine_OwnLoginResponseClass()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert - The controller must NOT define its own LoginResponse class.
        // It should use Shared.DTOs.LoginResponse instead.
        // We check that "public class LoginResponse" or "private class LoginResponse"
        // does NOT appear in the controller file.
        Assert.DoesNotContain("public class LoginResponse", content);
        Assert.DoesNotContain("private class LoginResponse", content);
        Assert.DoesNotContain("internal class LoginResponse", content);
    }

    [Fact]
    public void AuthController_ShouldNotDefine_OwnLoginUserInfoClass()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert - The controller must NOT define its own LoginUserInfo class
        Assert.DoesNotContain("public class LoginUserInfo", content);
        Assert.DoesNotContain("private class LoginUserInfo", content);
        Assert.DoesNotContain("internal class LoginUserInfo", content);
    }

    [Fact]
    public void AuthController_ShouldUse_SharedDTOs_LoginResponse()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert - Controller should reference Shared.DTOs.LoginResponse explicitly
        Assert.Contains("Shared.DTOs.LoginResponse", content);
    }

    [Fact]
    public void AuthController_ShouldUse_SharedDTOs_UserInfo()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Assert - Controller should use UserInfo from the Shared DTOs
        Assert.Contains("new UserInfo", content);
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
