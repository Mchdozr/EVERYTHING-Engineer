using System.Text.RegularExpressions;
using Bunit;
using EstokDemo.Blazor.Components.Shared;
using EstokDemo.Blazor.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Performance;

public class StaticAssetOptimizationTests
{
    [Fact]
    public void LoginDocument_ShouldStayWithinRenderBlockingStylesheetBudget()
    {
        var root = FindProjectRoot();
        var app = Read(root, "EstokDemo.Blazor", "Components", "App.razor");
        var routeStyles = Read(root, "EstokDemo.Blazor", "Components", "Shared", "RouteStyles.razor");

        Assert.DoesNotContain("fonts.googleapis.com", app);
        Assert.DoesNotContain("fonts.gstatic.com", app);
        Assert.DoesNotContain("simple-bar-chart.css", app);
        Assert.DoesNotContain("products.css", app);
        Assert.Contains("<RouteStyles @rendermode=\"InteractiveServer\" />", app);

        var globalStylesheets = Regex.Matches(app, "<link[^>]+rel=\"stylesheet\"", RegexOptions.IgnoreCase).Count;
        var loginStylesheets = Regex.Matches(routeStyles, "login-page\\.css|empty-layout\\.css", RegexOptions.IgnoreCase).Count;
        Assert.True(globalStylesheets + loginStylesheets <= 5,
            $"Login render-blocking stylesheet count was {globalStylesheets + loginStylesheets}, expected <= 5.");
    }

    [Fact]
    public void BrandTypographyAndMobileDrawer_ShouldStaySelfHostedAndVisible()
    {
        var root = FindProjectRoot();
        var design = Read(root, "EstokDemo.Blazor", "wwwroot", "css", "glasstock-design-system.css");
        var nav = Read(root, "EstokDemo.Blazor", "Components", "Layout", "NavMenu.razor.css");
        var fonts = Path.Combine(root, "EstokDemo.Blazor", "wwwroot", "fonts");

        Assert.DoesNotContain("fonts.googleapis.com", design);
        Assert.DoesNotContain("fonts.gstatic.com", design);
        Assert.Contains("@font-face", design);
        Assert.Contains("Space Grotesk", design);
        Assert.Contains("/fonts/space-grotesk-latin-wght.woff2", design);
        Assert.Contains("IBM Plex Mono", design);
        Assert.Contains(".gs-menu-toggle.gs-menu-toggle--mobile", design);
        Assert.Contains("display: flex !important", design);
        Assert.Contains("#sidebar a.sidebar-nav-item", design);
        Assert.Contains("text-transform: uppercase", nav);
        Assert.Contains("font-family: var(--gs-font-heading)", nav);

        Assert.True(File.Exists(Path.Combine(fonts, "space-grotesk-latin-wght.woff2")));
        Assert.True(File.Exists(Path.Combine(fonts, "ibm-plex-mono-latin-400.woff2")));
        Assert.True(File.Exists(Path.Combine(fonts, "ibm-plex-mono-latin-500.woff2")));
    }

    [Fact]
    public void RouteStyles_ShouldLoadShellAndPageCssByRoute()
    {
        var root = FindProjectRoot();
        var routeStyles = Read(root, "EstokDemo.Blazor", "Components", "Shared", "RouteStyles.razor");
        var app = Read(root, "EstokDemo.Blazor", "Components", "App.razor");

        Assert.Contains("EstokDemo.Blazor.styles.css", app);
        Assert.Contains("/products", routeStyles);
        Assert.Contains("products.css", routeStyles);
        Assert.Contains("/reports/advanced", routeStyles);
        Assert.Contains("advanced-reports.css", routeStyles);
        Assert.Contains("/invoices", routeStyles);
        Assert.Contains("invoice-detail.css", routeStyles);

        foreach (var stylesheet in new[]
        {
            "home-page.css", "login-page.css", "products.css", "stock-movements.css",
            "stock-movement-edit.css", "sales-orders.css", "quick-sale.css", "invoices.css",
            "invoice-detail.css", "einvoice-history.css", "advanced-reports.css", "settings.css",
            "user-management.css"
        })
        {
            Assert.DoesNotContain(
                "::deep",
                Read(root, "EstokDemo.Blazor", "wwwroot", "css", stylesheet));
        }

        var project = Read(root, "EstokDemo.Blazor", "EstokDemo.Blazor.csproj");
        Assert.Contains("<None Remove=\"@(RouteCss)\"", project);
        Assert.Contains("<None Remove=\"Components\\Shared\\SimpleBarChart.razor.css\"", project);
        Assert.DoesNotContain("<ScopedCssInput Remove=", project);

        var componentsRoot = Path.Combine(root, "EstokDemo.Blazor", "Components");
        var simpleBarCallSites = Directory
            .EnumerateFiles(componentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith("SimpleBarChart.razor", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("<SimpleBarChart", StringComparison.Ordinal))
            .ToArray();
        Assert.Empty(simpleBarCallSites);
    }

    [Fact]
    public void RouteStyles_ShouldUpdateAfterProgrammaticNavigation_AndNormalizeCaseQueryAndFragment()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton(new UiErrorHelper(NullLogger<UiErrorHelper>.Instance));
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/login");
        var component = context.Render<RouteStyles>();
        Assert.Equal("css/login-page.css?v=20261009-p0", component.Find("link").GetAttribute("href"));

        navigation.NavigateTo("/Products?tab=active#grid");

        component.WaitForAssertion(() =>
            Assert.Equal("css/products.css?v=20261009-p0", component.Find("link").GetAttribute("href")));
    }

    [Fact]
    public void NestedLayoutRegression_ProgrammaticNavigation_ShouldReplaceRatherThanDuplicateHeadStyle()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton(new UiErrorHelper(NullLogger<UiErrorHelper>.Instance));
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/");
        var component = context.Render<RouteStyles>();

        navigation.NavigateTo("/products");
        navigation.NavigateTo("/invoices/42");

        component.WaitForAssertion(() =>
        {
            var links = component.FindAll("link");
            Assert.Single(links);
            Assert.Equal("css/invoice-detail.css?v=20261009-p0", links[0].GetAttribute("href"));
        });
    }

    [Fact]
    public void StaticPipeline_ShouldCompressAndApplySafeCachePolicies()
    {
        var root = FindProjectRoot();
        var program = Read(root, "EstokDemo.Blazor", "Program.cs");

        Assert.Contains("AddResponseCompression", program);
        Assert.Contains("BrotliCompressionProvider", program);
        Assert.Contains("GzipCompressionProvider", program);
        Assert.Contains("UseResponseCompression", program);
        Assert.Contains("public,max-age=31536000,immutable", program);
        Assert.Contains("no-cache", program);
        Assert.Contains("Vary", program);
        Assert.Contains("StartsWith(\".\")", program);
    }

    [Fact]
    public async Task StaticPipeline_ShouldReturnCompressedVersionedCssWithVaryAndImmutableCache()
    {
        await using var factory = new BlazorFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/css/glasstock-design-system.css?v=20261009-p0");
        request.Headers.AcceptEncoding.ParseAdd("br, gzip");

        using var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        Assert.Contains(response.Content.Headers.ContentEncoding, value => value is "br" or "gzip");
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        Assert.Equal(TimeSpan.FromDays(365), response.Headers.CacheControl?.MaxAge);
        Assert.True(response.Headers.CacheControl?.Public);
        Assert.Contains(
            "immutable",
            response.Headers.CacheControl?.Extensions.Select(x => x.Name) ?? []);
    }

    [Fact]
    public async Task StaticPipeline_ShouldRevalidateUnversionedAssetsAndRejectDotfiles()
    {
        await using var factory = new BlazorFactory();
        using var client = factory.CreateClient();

        using var asset = await client.GetAsync("/app.css");
        Assert.True(asset.Headers.CacheControl?.NoCache);
        Assert.True(asset.Headers.CacheControl?.MustRevalidate);

        var root = FindProjectRoot();
        var hiddenAsset = Path.Combine(root, "EstokDemo.Blazor", "wwwroot", "test-assets", ".hidden.css");
        Assert.True(File.Exists(hiddenAsset), "Dotfile fixture fiziksel olarak mevcut olmalı.");

        using var dotfile = await client.GetAsync("/test-assets/.hidden.css");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, dotfile.StatusCode);
        Assert.Equal("nosniff", dotfile.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public void PleskProxy_ShouldDisableBufferingOnlyForBlazorHub()
    {
        var root = FindProjectRoot();
        var config = Read(root, "scripts", "plesk-vhost-nginx.conf");
        var deploy = Read(root, "scripts", "deploy-plesk.sh");

        Assert.Contains("location ^~ /_blazor", config);
        Assert.Single(Regex.Matches(config, "proxy_buffering off;").Cast<Match>());
        Assert.Contains("gzip", config);
        Assert.Contains("plesk-vhost-nginx.conf", deploy);
    }

    [Fact]
    public void PleskRecovery_ShouldPreserveApiWafAndValidateRealSignalRHandshake()
    {
        var root = FindProjectRoot();
        var script = Read(root, "scripts", "plesk-fix-blazor-ws.sh");

        Assert.Contains("set -euo pipefail", script);
        Assert.Contains("API WAF unchanged", script);
        Assert.DoesNotContain(
            "domain --update-web-app-firewall \"$API_DOMAIN\"",
            script,
            StringComparison.Ordinal);
        Assert.Contains("connectionToken", script);
        Assert.Contains("negotiate_status", script);
        Assert.Contains("\"200\"", script);
        Assert.Contains("Sec-WebSocket-Protocol: blazorpack", script);
        Assert.Contains("ws_status", script);
        Assert.Contains("\"101\"", script);
        Assert.Contains("Upgrade:[[:space:]]*websocket", script);
        Assert.Contains("command -v jq", script);
        Assert.Contains("command -v python3", script);
        Assert.DoesNotContain("-w \"ws:%{http_code}", script);
    }

    [Fact]
    public void CssCopyTarget_ShouldContainOnlyRouteReferencedGeneratedAssets()
    {
        var root = FindProjectRoot();
        var project = Read(root, "EstokDemo.Blazor", "EstokDemo.Blazor.csproj");
        var copiedCss = Regex.Matches(
                project,
                "DestinationFiles=\"wwwroot\\\\css\\\\([^\"]+\\.css)\"",
                RegexOptions.IgnoreCase)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "login-page.css", "home-page.css", "sales-orders.css", "advanced-reports.css",
            "products.css", "stock-movements.css", "stock-movement-edit.css", "quick-sale.css",
            "user-management.css", "invoices.css"
        };

        Assert.Equal(expected.Order(), copiedCss.Order());
        Assert.Contains("ValidateRouteCssAssets", project);
    }

    [Fact]
    public async Task PublishedRouteStylesheets_ShouldAllExistAndBeServed()
    {
        var root = FindProjectRoot();
        var stylesheets = new[]
        {
            "home-page.css", "login-page.css", "products.css", "stock-movements.css",
            "stock-movement-edit.css", "sales-orders.css", "quick-sale.css", "invoices.css",
            "invoice-detail.css", "einvoice-history.css", "advanced-reports.css", "settings.css",
            "user-management.css"
        };
        await using var factory = new BlazorFactory();
        using var client = factory.CreateClient();

        foreach (var stylesheet in stylesheets)
        {
            Assert.True(
                File.Exists(Path.Combine(root, "EstokDemo.Blazor", "wwwroot", "css", stylesheet)),
                $"Route stylesheet fiziksel olarak bulunamadı: {stylesheet}");
            using var response = await client.GetAsync($"/css/{stylesheet}?v=20261009-p0");
            response.EnsureSuccessStatusCode();
            Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task FullReloadOptOut_ShouldBePresentInRenderedDocument()
    {
        await using var factory = new BlazorFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/login");

        Assert.Contains("<body data-enhance-nav=\"false\">", html);
        Assert.DoesNotContain("data-enhance-nav=\"true\"", html);
    }

    [Fact]
    public void FirstPageAssetMeasurement_ShouldEnforceBudgets()
    {
        var root = FindProjectRoot();
        var script = Read(root, "tests", "performance", "measure-first-page-assets.ps1");

        Assert.Contains("MaxStylesheetCount = 5", script);
        Assert.Contains("MaxCompressedCssBytes = 102400", script);
        Assert.Contains("Accept-Encoding", script);
    }

    private static string Read(string root, params string[] parts) =>
        File.ReadAllText(Path.Combine([root, .. parts]));

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Proje kökü bulunamadı.");
    }

    private sealed class BlazorFactory : WebApplicationFactory<BlazorProgramMarker>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ApiSettings:BaseUrl"] = "http://localhost:5015"
                });
            });
        }
    }
}
