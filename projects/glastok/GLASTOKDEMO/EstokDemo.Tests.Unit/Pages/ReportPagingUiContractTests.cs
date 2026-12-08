using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

public sealed class ReportPagingUiContractTests
{
    [Fact]
    public void StockReport_FilterInvalidation_ShouldClearBothTabsAndCancelStaleRequest()
    {
        var source = ReadPage("StockReport.razor");
        var invalidationStart = source.IndexOf("private void InvalidateFilterResults()", StringComparison.Ordinal);
        var nextMethod = source.IndexOf("private Task LoadActiveTab()", invalidationStart, StringComparison.Ordinal);
        var invalidation = source[invalidationStart..nextMethod];

        Assert.Contains("_reportLoadCts?.Cancel();", invalidation);
        Assert.Contains("_allItems = new();", invalidation);
        Assert.Contains("_lowItems = new();", invalidation);
        Assert.Contains("_loading = true;", invalidation);
        Assert.Contains("Interlocked.Increment(ref _reportRequestVersion)", invalidation);
        Assert.Contains("requestVersion != _reportRequestVersion", source);
        Assert.Contains("await LoadActiveTab();", source);
    }

    [Fact]
    public void AdvancedReports_ShouldUseIndependentPageSizes()
    {
        var source = ReadPage("AdvancedReports.razor");

        Assert.Contains("private int profitabilityPageSize = 50;", source);
        Assert.Contains("private int agingPageSize = 50;", source);
        Assert.Contains("profitabilityPage, profitabilityPageSize", source);
        Assert.Contains("agingPage, agingPageSize, agingWarehouseId", source);
        Assert.DoesNotContain("reportPageSize", source);
        Assert.Contains("trendsRequestGate.Begin()", source);
        Assert.Contains("topSellingRequestGate.Begin()", source);
        Assert.Contains("profitabilityRequestGate.Begin()", source);
        Assert.Contains("agingRequestGate.Begin()", source);
        Assert.Contains("InvalidateAllRequests();", source);

        var profitabilityHandler = SliceMethod(
            source,
            "private async Task OnProfitabilityPageSizeChanged(int size)",
            "private async Task OnAgingPageChanged(int page)");
        Assert.Contains("profitabilityPageSize = size;", profitabilityHandler);
        Assert.Contains("profitabilityPage = 1;", profitabilityHandler);
        Assert.Contains("await LoadProfitability();", profitabilityHandler);
        Assert.DoesNotContain("agingPageSize", profitabilityHandler);

        var agingHandler = SliceMethod(
            source,
            "private async Task OnAgingPageSizeChanged(int size)",
            "private string FormatCurrency");
        Assert.Contains("agingPageSize = size;", agingHandler);
        Assert.Contains("agingPage = 1;", agingHandler);
        Assert.Contains("await LoadAging();", agingHandler);
        Assert.DoesNotContain("profitabilityPageSize", agingHandler);
    }

    private static string ReadPage(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var path = Path.Combine(
                directory.FullName,
                "EstokDemo.Blazor",
                "Components",
                "Pages",
                fileName);
            if (File.Exists(path))
                return File.ReadAllText(path);
            directory = directory.Parent;
        }

        throw new FileNotFoundException(fileName);
    }

    private static string SliceMethod(string source, string startMarker, string endMarker)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        var end = source.IndexOf(endMarker, start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        return source[start..end];
    }
}
