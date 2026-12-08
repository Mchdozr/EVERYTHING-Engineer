using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

/// <summary>
/// Tests to verify Login.razor navigation behavior and MainLayout auth initialization.
/// </summary>
public class LoginPageTests
{
    // ---------------------------------------------------------------
    // Login page: forceLoad: false + no per-page rendermode
    // ---------------------------------------------------------------

    [Fact]
    public void LoginPage_ShouldUse_HardNavigation_AfterSuccessfulLogin()
    {
        var projectRoot = FindProjectRoot();
        var loginPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages", "Login.razor");
        Assert.True(File.Exists(loginPath));
        var content = File.ReadAllText(loginPath);
        // GÜV-13: tarayıcıya token değil tek kullanımlık bilet verilir; çerez /bff/complete-login ile alınır.
        Assert.Contains("glasstockAuth.completeLogin\", ticket, target", content);
        Assert.DoesNotContain("session.Token", content);
        Assert.DoesNotContain("RefreshToken", content);
    }

    [Fact]
    public void LoginPage_ShouldNotHave_PerPageRenderMode()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var loginPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages", "Login.razor");

        if (!File.Exists(loginPath))
        {
            return;
        }

        var content = File.ReadAllText(loginPath);

        // Assert - Render mode is set globally in App.razor, not per-page
        Assert.DoesNotContain("@rendermode InteractiveServer", content);
    }

    [Fact]
    public void LoginPage_ShouldHave_NavigateToReturnUrl_Method()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var loginPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages", "Login.razor");

        if (!File.Exists(loginPath))
        {
            return;
        }

        var content = File.ReadAllText(loginPath);

        // Assert - Should have a method for return URL navigation
        Assert.Contains("NavigateToReturnUrl", content);
    }

    [Fact]
    public void LoginPage_ShouldValidate_ReturnUrl_AsRelative()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var loginPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages", "Login.razor");

        if (!File.Exists(loginPath))
        {
            return;
        }

        var content = File.ReadAllText(loginPath);

        // Assert - Return URL validation: must check it starts with "/" and not "//"
        Assert.Contains("StartsWith(\"/\")", content);
        Assert.Contains("StartsWith(\"//\")", content);
    }

    // ---------------------------------------------------------------
    // MainLayout: circuit auth restore (CircuitAuthGate → AuthService.InitializeAsync)
    // ---------------------------------------------------------------

    [Fact]
    public void MainLayout_ShouldCall_CircuitBootstrap_EnsureAppReadyAsync()
    {
        var projectRoot = FindProjectRoot();
        var layoutPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor");

        Assert.True(File.Exists(layoutPath), "MainLayout.razor should exist at EstokDemo.Blazor/Components/Layout/MainLayout.razor");

        var content = File.ReadAllText(layoutPath);

        Assert.Contains("CircuitBootstrap.EnsureAppReadyAsync()", content);
        Assert.Contains("OnAfterRenderAsync", content);
    }

    [Fact]
    public void MainLayout_ShouldInject_AuthService()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var layoutPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor");

        if (!File.Exists(layoutPath))
        {
            return;
        }

        var content = File.ReadAllText(layoutPath);

        // Assert - AuthService must be injected
        Assert.Contains("@inject AuthService AuthService", content);
    }

    [Fact]
    public void Pages_ShouldBeProtectedAtHttpLevel_WithPublicPagesOptingOut()
    {
        // GÜV-13: oturumsuz istek Blazor başlamadan sunucuda girişe yönlenir (eski auth-boot.js yerine).
        var projectRoot = FindProjectRoot();
        var pages = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages");
        var app = File.ReadAllText(Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "App.razor"));

        Assert.Contains("@attribute [Authorize]", File.ReadAllText(Path.Combine(pages, "_Imports.razor")));
        foreach (var page in new[] { "Login.razor", "ForgotPassword.razor", "Error.razor", "NotFound.razor" })
            Assert.Contains("AllowAnonymous", File.ReadAllText(Path.Combine(pages, page)));

        Assert.DoesNotContain("auth-boot.js", app);
        Assert.False(File.Exists(Path.Combine(projectRoot, "EstokDemo.Blazor", "wwwroot", "js", "auth-boot.js")));
        var authIndex = app.IndexOf("js/auth.js", StringComparison.Ordinal);
        var blazorIndex = app.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal);
        Assert.True(authIndex >= 0 && authIndex < blazorIndex);
    }

    [Fact]
    public void MainLayout_ShouldGateShell_UntilAuthenticated()
    {
        var projectRoot = FindProjectRoot();
        var layoutPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor");

        Assert.True(File.Exists(layoutPath));
        var content = File.ReadAllText(layoutPath);

        Assert.Contains("_shellReady", content);
        Assert.Contains("gs-auth-boot", content);
        Assert.Contains("forceLoad: true", content);
    }

    [Fact]
    public void MainLayout_ShouldInitialize_OnFirstRenderOnly()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var layoutPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor");

        if (!File.Exists(layoutPath))
        {
            return;
        }

        var content = File.ReadAllText(layoutPath);

        // Assert - Should use OnAfterRenderAsync with firstRender guard
        Assert.Contains("OnAfterRenderAsync", content);
        Assert.Contains("firstRender", content);
        // Should track initialization to prevent duplicate calls
        Assert.Contains("_authInitialized", content);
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
