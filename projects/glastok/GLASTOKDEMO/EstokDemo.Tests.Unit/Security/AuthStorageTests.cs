using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// Tests to ensure authentication tokens are stored securely
/// </summary>
public class AuthStorageTests
{
    [Fact]
    public void AuthJs_ShouldNotStore_TokensInLocalStorage()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var authJsPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "wwwroot", "js", "auth.js");

        if (!File.Exists(authJsPath))
        {
            // Skip if file doesn't exist
            return;
        }

        var content = File.ReadAllText(authJsPath);

        // Act & Assert
        // Should not use localStorage.setItem for tokens
        Assert.DoesNotContain("localStorage.setItem('glasstock-auth-token'", content);
        Assert.DoesNotContain("localStorage.setItem(\"glasstock-auth-token\"", content);
    }

    [Fact]
    public void AuthJs_ShouldNotKeepTokens_InAnyBrowserStorage()
    {
        // GÜV-13 (BFF): token'lar sunucu tarafı oturumda; tarayıcıda yalnızca HttpOnly oturum çerezi var.
        var projectRoot = FindProjectRoot();
        var content = File.ReadAllText(Path.Combine(projectRoot, "EstokDemo.Blazor", "wwwroot", "js", "auth.js"));

        Assert.DoesNotContain("sessionStorage.setItem", content);
        Assert.DoesNotContain("localStorage.setItem", content);
        Assert.DoesNotContain("document.cookie", content);
        Assert.DoesNotContain("Authorization", content);
        Assert.DoesNotContain("getToken", content);
        Assert.Contains("/bff/complete-login", content);
        Assert.Contains("/bff/logout", content);
        // Güncellemeden önce açık kalan sekmelerin eski token'ları silinir.
        Assert.Contains("sessionStorage.removeItem(key)", content);
    }

    [Fact]
    public void AuthController_ShouldSet_HttpOnlyCookie()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Act & Assert
        // Should set HttpOnly cookie
        Assert.Contains("HttpOnly = true", content);
        Assert.Contains("SameSite", content);
    }

    [Fact]
    public void AuthController_ShouldHave_LogoutEndpoint()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "AuthController.cs");

        if (!File.Exists(controllerPath))
        {
            return;
        }

        var content = File.ReadAllText(controllerPath);

        // Act & Assert
        Assert.Contains("[HttpPost(\"logout\")]", content);
        Assert.Contains("Cookies.Delete", content);
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory, "EstokDemo.Blazor")) &&
                Directory.Exists(Path.Combine(directory, "EstokDemo.API")))
            {
                return directory;
            }
            directory = Directory.GetParent(directory)?.FullName;
        }

        return Directory.GetCurrentDirectory();
    }
}
