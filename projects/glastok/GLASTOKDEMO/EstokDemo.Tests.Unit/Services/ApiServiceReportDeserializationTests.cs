using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// Tests to verify that ApiService correctly deserializes PagedResultDto responses
/// from report endpoints (stock-levels, low-stock, profitability, stock-aging).
/// These endpoints return PagedResultDto&lt;T&gt; but ApiService must extract .Items as List&lt;T&gt;.
/// </summary>
public class ApiServiceReportDeserializationTests
{
    [Fact]
    public void ApiService_GetStockLevelsAsync_ShouldDeserialize_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var apiServicePath = Path.Combine(projectRoot, "EstokDemo.Shared", "Services", "ApiService.cs");

        Assert.True(File.Exists(apiServicePath), "ApiService.cs should exist at EstokDemo.Shared/Services/ApiService.cs");

        var content = File.ReadAllText(apiServicePath);

        // Assert - GetStockLevelsAsync must deserialize as PagedResultDto, not List
        Assert.Contains("PagedResultDto<StockReportDto>", content);
        Assert.DoesNotContain("GetFromJsonAsync<List<StockReportDto>>", content);
    }

    [Fact]
    public void ApiService_GetLowStockAsync_ShouldDeserialize_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var apiServicePath = Path.Combine(projectRoot, "EstokDemo.Shared", "Services", "ApiService.cs");

        Assert.True(File.Exists(apiServicePath), "ApiService.cs should exist at EstokDemo.Shared/Services/ApiService.cs");

        var content = File.ReadAllText(apiServicePath);

        // Assert - GetLowStockAsync must deserialize as PagedResultDto, not List
        Assert.Contains("PagedResultDto<LowStockReportDto>", content);
        Assert.DoesNotContain("ReadFromJsonAsync<List<LowStockReportDto>>", content);
    }

    [Fact]
    public void ApiService_GetProfitabilityReportAsync_ShouldDeserialize_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var apiServicePath = Path.Combine(projectRoot, "EstokDemo.Shared", "Services", "ApiService.cs");

        Assert.True(File.Exists(apiServicePath), "ApiService.cs should exist at EstokDemo.Shared/Services/ApiService.cs");

        var content = File.ReadAllText(apiServicePath);

        // Assert - GetProfitabilityReportAsync must deserialize as PagedResultDto, not List
        Assert.Contains("PagedResultDto<ProfitabilityReportDto>", content);
        Assert.DoesNotContain("ReadFromJsonAsync<List<ProfitabilityReportDto>>", content);
    }

    [Fact]
    public void ApiService_GetStockAgingReportAsync_ShouldDeserialize_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var apiServicePath = Path.Combine(projectRoot, "EstokDemo.Shared", "Services", "ApiService.cs");

        Assert.True(File.Exists(apiServicePath), "ApiService.cs should exist at EstokDemo.Shared/Services/ApiService.cs");

        var content = File.ReadAllText(apiServicePath);

        // Assert - GetStockAgingReportAsync must deserialize as PagedResultDto, not List
        Assert.Contains("PagedResultDto<StockAgingReportDto>", content);
        Assert.DoesNotContain("ReadFromJsonAsync<List<StockAgingReportDto>>", content);
    }

    [Fact]
    public void ApiService_SalesTrends_ShouldDeserialize_DailyList()
    {
        // Arrange - sales-trends returns one row per day (at most 366, PRF-04), not a page
        var projectRoot = FindProjectRoot();
        var apiServicePath = Path.Combine(projectRoot, "EstokDemo.Shared", "Services", "ApiService.cs");

        Assert.True(File.Exists(apiServicePath), "ApiService.cs should exist at EstokDemo.Shared/Services/ApiService.cs");

        var content = File.ReadAllText(apiServicePath);

        Assert.Contains("ReadFromJsonAsync<List<SalesTrendReportDto>>", content);
        Assert.DoesNotContain("PagedResultDto<SalesTrendReportDto>", content);
    }

    [Fact]
    public void ReportsController_StockLevels_ShouldReturn_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "ReportsController.cs");

        Assert.True(File.Exists(controllerPath), "ReportsController.cs should exist");

        var content = File.ReadAllText(controllerPath);

        // Assert - Controller must return PagedResultDto for stock-levels
        Assert.Contains("PagedResultDto<StockReportDto>", content);
    }

    [Fact]
    public void ReportsController_LowStock_ShouldReturn_PagedResultDto()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var controllerPath = Path.Combine(projectRoot, "EstokDemo.API", "Controllers", "ReportsController.cs");

        Assert.True(File.Exists(controllerPath), "ReportsController.cs should exist");

        var content = File.ReadAllText(controllerPath);

        // Assert - Controller must return PagedResultDto for low-stock
        Assert.Contains("PagedResultDto<LowStockReportDto>", content);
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
