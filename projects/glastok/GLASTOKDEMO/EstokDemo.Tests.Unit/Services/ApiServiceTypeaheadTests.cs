using System.Net;
using System.Text;
using EstokDemo.Shared.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class ApiServiceTypeaheadTests
{
    [Fact]
    public async Task BarcodeLookup_ReturnsProduct_AndUsesExactEndpoint()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"id":7,"code":"P-7","name":"Product","barcode":"8690007","unitPrice":10}""",
                Encoding.UTF8,
                "application/json")
        });
        var service = CreateService(handler);

        var product = await service.GetProductByBarcodeAsync("869 0007", CancellationToken.None);

        Assert.NotNull(product);
        Assert.Equal(7, product!.Id);
        Assert.Equal("/api/products/barcode/869%200007", handler.LastRequest!.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task BarcodeLookup_ReturnsNull_ForNotFound()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var service = CreateService(handler);

        Assert.Null(await service.GetProductByBarcodeAsync("missing", CancellationToken.None));
    }

    [Fact]
    public async Task BarcodeLookup_PropagatesNetworkFailure()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("network"));
        var service = CreateService(handler);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.GetProductByBarcodeAsync("869", CancellationToken.None));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 19)]
    public async Task Typeahead_PreservesRequestedSmallPageSize(bool products, int pageSize)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);

        if (products)
            await service.SearchProductsAsync("ab", pageSize);
        else
            await service.SearchCustomersAsync("ab", pageSize);

        Assert.Contains($"pageSize={pageSize}", handler.LastRequest!.RequestUri!.Query);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    public async Task Typeahead_SearchesFromTheFirstCharacter(string term)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);

        await service.SearchCustomersAsync(term, 30);
        Assert.Contains("term=", handler.LastRequest!.RequestUri!.Query);
        Assert.Contains("pageSize=30", handler.LastRequest.RequestUri.Query);

        await service.SearchProductsAsync(term, 30);
        Assert.Contains("searchTerm=", handler.LastRequest.RequestUri.Query);
        Assert.Contains("pageSize=30", handler.LastRequest.RequestUri.Query);
    }

    [Fact]
    public async Task Typeahead_ClampsPageSizeToFifty()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        });
        var service = CreateService(handler);

        await service.SearchProductsAsync("ab", 500);

        Assert.Contains("pageSize=50", handler.LastRequest!.RequestUri!.Query);
    }

    private static ApiService CreateService(HttpMessageHandler handler)
        => new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test") });

    private sealed class StubHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(responseFactory(request));
        }
    }
}
