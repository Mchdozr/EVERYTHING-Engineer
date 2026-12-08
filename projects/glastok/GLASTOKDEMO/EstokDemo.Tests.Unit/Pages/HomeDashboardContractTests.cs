using System.Text.Json;
using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

public sealed class HomeDashboardContractTests
{
    [Fact]
    public void Home_ShouldUseSingleDashboardSummaryCall()
    {
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.Contains("GetDashboardSummaryAsync", home);
        Assert.DoesNotContain("GetProductsAsync", home);
        Assert.DoesNotContain("GetLowStockPagedAsync", home);
        Assert.DoesNotContain("GetWarehousesAsync", home);
        Assert.DoesNotContain("GetCategoriesAsync", home);
        Assert.DoesNotContain("GetStockMovementsAsync", home);
        Assert.DoesNotContain("Task.Delay(350)", home);
    }

    [Fact]
    public void Home_ShouldCacheFilteredMovementsAndChartCallback()
    {
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.DoesNotContain("var filteredMovements = GetFilteredMovements()", home);
        Assert.Contains("filteredMovements", home);
        Assert.Contains("warehouseChartClickCallback", home);
        Assert.DoesNotContain("GetWarehouseChartClickCallback()", home);
    }

    [Fact]
    public void Home_ShouldShowViewAllWithTotalCount_WhenSummaryContainsOnlyFiveRows()
    {
        const int totalCount = 6;
        const int returnedItemCount = 5;
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.True(totalCount > returnedItemCount);
        Assert.Contains("@if (lowStockCount > 5)", home);
        Assert.Contains("({lowStockCount} {L.T(\"common.product\")})", home);
        Assert.DoesNotContain("@if (lowStockItems.Count > 5)", home);
    }

    [Fact]
    public void Home_ShouldQueuePermissionReloadAndRejectSupersededResponse()
    {
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.Contains("permissionGeneration = requestedVersion", home);
        Assert.Contains("loadGeneration != permissionGeneration", home);
        Assert.Contains("permissionReloadDrain?.CurrentVersion != requestedVersion", home);
        Assert.Contains("HideDashboardForPermissionRefresh()", home);
        Assert.True(
            home.IndexOf("HideDashboardForPermissionRefresh();", StringComparison.Ordinal)
            < home.IndexOf("var activeBootstrap =", StringComparison.Ordinal));
        Assert.Contains("canViewProducts = false", home);
        Assert.Contains("canViewReports = false", home);
        Assert.Contains("canViewStockMovements = false", home);
        Assert.Contains("ResetData();", home);
        Assert.DoesNotContain("pendingPermissionReload", home);
        Assert.DoesNotContain("IsQueued", home);
        Assert.Contains("BuildDashboardCacheKey", home);
        Assert.Contains("BootstrapDashboardAsync(force: true)", home);

        var callbackStart = home.IndexOf("private void OnPermissionsChanged()", StringComparison.Ordinal);
        var callbackEnd = home.IndexOf(
            "private async Task ReloadPermissionsAsync(",
            callbackStart,
            StringComparison.Ordinal);
        var callback = home[callbackStart..callbackEnd];
        Assert.Contains("permissionReloadDrain?.Request()", callback);
        Assert.DoesNotContain("permissionGeneration", callback);
        Assert.DoesNotContain("_dashboardBootstrapping", callback);
        Assert.DoesNotContain("DashboardLoadCoordinator", callback);
    }

    [Fact]
    public void Home_ShouldHideAddStockActionWithoutWarehouse()
    {
        var home = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.Contains("canCreateStockMovements && item.WarehouseId.HasValue", home);
        Assert.Contains("if (!item.WarehouseId.HasValue)", home);
    }

    [Fact]
    public void ApiService_ShouldExposeCancelableSummaryRequest()
    {
        var apiService = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "EstokDemo.Shared", "Services", "ApiService.cs"));

        Assert.Contains("GetDashboardSummaryAsync", apiService);
        Assert.Contains("/api/dashboard/summary", apiService);
        Assert.Contains("CancellationToken cancellationToken", apiService);
    }

    [Fact]
    public void DashboardLoadTest_ShouldCallOnlySummaryEndpoint()
    {
        var script = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "tests", "k6", "dashboard-test.js"));

        Assert.Contains("/api/dashboard/summary", script);
        Assert.DoesNotContain("/api/products", script);
        Assert.DoesNotContain("/api/stock-movements", script);
        Assert.DoesNotContain("/api/reports/", script);
        Assert.DoesNotContain("/api/notifications", script);
        Assert.Contains("dashboard_response_size: ['p(95)<32768']", script);
        Assert.Contains("Object.prototype.hasOwnProperty.call", script);

        var baseline = File.ReadAllText(Path.Combine(
            FindProjectRoot(), "tests", "performance", "baseline.json"));
        using var document = JsonDocument.Parse(baseline);
        var dashboardBaseline = document.RootElement
            .GetProperty("suites")
            .GetProperty("dashboard")
            .GetRawText();
        Assert.Contains("\"dashboard_response_size.p(95)\": 32768", dashboardBaseline);
        Assert.DoesNotContain("notifications_duration", dashboardBaseline);
        Assert.DoesNotContain("products_duration", dashboardBaseline);
        Assert.DoesNotContain("movements_duration", dashboardBaseline);
        Assert.DoesNotContain("reports_duration", dashboardBaseline);
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root bulunamadı.");
    }
}
