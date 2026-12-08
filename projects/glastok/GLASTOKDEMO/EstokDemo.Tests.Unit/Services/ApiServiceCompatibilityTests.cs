using System.Net;
using System.Text;
using System.Text.Json;
using EstokDemo.Application.DTOs;
using EstokDemo.Shared.DTOs;
using EstokDemo.Shared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class ApiServiceCompatibilityTests
{
    [Theory]
    [InlineData(true, "/api/reports/low-stock?pageNumber=1&pageSize=37")]
    [InlineData(false, "/api/reports/stock-levels?pageNumber=1&pageSize=37")]
    public async Task LegacySingleIntPaging_ShouldRemainPageSize(
        bool lowStock,
        string expectedPath)
    {
        using var handler = new CaptureHandler(PagedJson);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var service = new ApiService(client, NullLogger<ApiService>.Instance);

        if (lowStock)
            await service.GetLowStockPagedAsync(37);
        else
            await service.GetStockLevelsPagedAsync(37);

        Assert.Equal(expectedPath, handler.RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task LegacyListMethods_ShouldDelegateToFirstPage()
    {
        using var handler = new CaptureHandler(PagedJson);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var service = new ApiService(client, NullLogger<ApiService>.Instance);

        var result = await service.GetProfitabilityReportAsync();

        Assert.Empty(result);
        Assert.Equal(
            "/api/reports/profitability?pageNumber=1&pageSize=50",
            handler.RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task LegacyStockLevels_ShouldCollectEveryPage()
    {
        const int totalCount = 451;
        using var handler = new PagedStockHandler(totalCount);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var service = new ApiService(client, NullLogger<ApiService>.Instance);

#pragma warning disable CS0618
        var result = await service.GetStockLevelsAsync();
#pragma warning restore CS0618

        Assert.Equal(totalCount, result.Count);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(
            "/api/reports/stock-levels?pageNumber=3&pageSize=200",
            handler.Requests[^1].PathAndQuery);
    }

    [Fact]
    public async Task LegacyStockLevels_Cancellation_ShouldStopBeforeRequest()
    {
        using var handler = new PagedStockHandler(451);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var service = new ApiService(client, NullLogger<ApiService>.Instance);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

#pragma warning disable CS0618
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetStockLevelsAsync(cancellation.Token));
#pragma warning restore CS0618

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void ActiveBlazorCallSites_ShouldUsePagedStockLevelsApi()
    {
        var projectRoot = FindProjectRoot();
        var blazorRoot = Path.Combine(projectRoot, "EstokDemo.Blazor");
        var sources = Directory.EnumerateFiles(blazorRoot, "*.*", SearchOption.AllDirectories)
            .Where(path => (path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        Assert.NotEmpty(sources);
        Assert.All(sources, path =>
            Assert.DoesNotContain(
                "ApiService.GetStockLevelsAsync(",
                File.ReadAllText(path),
                StringComparison.Ordinal));
        Assert.Contains(sources, path =>
            File.ReadAllText(path).Contains(
                "ApiService.GetStockLevelsPageAsync(",
                StringComparison.Ordinal));
    }

    private const string PagedJson =
        """{"items":[],"totalCount":0,"pageNumber":1,"pageSize":50}""";

    private sealed class CaptureHandler(string json) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class PagedStockHandler(int totalCount) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestUri = request.RequestUri!;
            Requests.Add(requestUri);
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(requestUri.Query);
            var pageNumber = int.Parse(query["pageNumber"]!);
            var pageSize = int.Parse(query["pageSize"]!);
            var firstId = (pageNumber - 1) * pageSize + 1;
            var count = Math.Max(0, Math.Min(pageSize, totalCount - firstId + 1));
            var page = new PagedResultDto<StockReportDto>
            {
                Items = Enumerable.Range(firstId, count)
                    .Select(id => new StockReportDto
                    {
                        ProductId = id,
                        ProductCode = $"P-{id}",
                        ProductName = $"Product {id}"
                    })
                    .ToList(),
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(page),
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("EstokDemo.Blazor project root not found.");
    }
}
