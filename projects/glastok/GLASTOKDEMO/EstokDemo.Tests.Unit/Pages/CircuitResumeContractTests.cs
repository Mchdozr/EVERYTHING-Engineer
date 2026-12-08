using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

public sealed class CircuitResumeContractTests
{
    [Fact]
    public void App_ShouldRecoverWhenBackgroundTabLosesTheCircuit()
    {
        var root = FindProjectRoot();
        var app = File.ReadAllText(Path.Combine(root, "EstokDemo.Blazor", "Components", "App.razor"));
        var resume = File.ReadAllText(Path.Combine(root, "EstokDemo.Blazor", "wwwroot", "js", "circuit-resume.js"));
        var css = File.ReadAllText(Path.Combine(root, "EstokDemo.Blazor", "wwwroot", "app.css"));

        Assert.Contains("id=\"components-reconnect-modal\"", app);
        Assert.Contains("js/circuit-resume.js", app);
        Assert.DoesNotContain("<script>", app);
        Assert.True(
            app.IndexOf("js/circuit-resume.js", StringComparison.Ordinal)
            < app.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal));
        Assert.Contains("__glastokCircuit", resume);

        Assert.Contains("visibilitychange", resume);
        Assert.Contains("glastokSession", resume);
        Assert.Contains("glastok-offer-extend", resume);
        Assert.Contains("OnReturnedFromBackground", resume);
        Assert.Contains("location.reload", resume);

        var warning = File.ReadAllText(Path.Combine(root, "EstokDemo.Blazor", "Components", "Shared", "SessionExpiryWarning.razor"));
        var loc = File.ReadAllText(Path.Combine(root, "EstokDemo.Shared", "Services", "LocalizationService.cs"));
        Assert.Contains("OnReturnedFromBackground", warning);
        Assert.Contains("session.backgroundMessage", warning);
        Assert.Contains("Oturumunuz düşmeden süre uzatılsın mı?", loc);
        Assert.Contains("components-reconnect-failed", resume);
        Assert.Contains("components-reconnect-rejected", resume);
        Assert.Contains(".home[aria-busy='true']", resume);

        var showRule = css.IndexOf(".components-reconnect-failed", StringComparison.Ordinal);
        var hideRule = css.IndexOf("[style*=\"display: none\"]", StringComparison.Ordinal);
        Assert.True(showRule >= 0 && hideRule >= 0);
        Assert.Contains(":not(.components-reconnect-failed)", css);
        Assert.Matches(
            @"#components-reconnect-modal\s*\{\s*display:\s*none\s*!important;",
            css);
    }

    [Fact]
    public void Home_ShouldClearLoadingWhenDashboardLoadEndsOrTimesOut()
    {
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        var loadStart = home.IndexOf("private async Task LoadDashboardData", StringComparison.Ordinal);
        var loadEnd = home.IndexOf("private void ResetData()", loadStart, StringComparison.Ordinal);
        var load = home[loadStart..loadEnd];

        Assert.Contains("loadTimeout.CancelAfter", load);
        Assert.Contains("IsRecoverableDashboardFailure", load);
        Assert.Contains("attempt < 2", load);
        Assert.Contains("finally", load);
        Assert.True(
            load.LastIndexOf("loading = false;", StringComparison.Ordinal)
            > load.IndexOf("finally", StringComparison.Ordinal));
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root bulunamadı.");
    }
}
