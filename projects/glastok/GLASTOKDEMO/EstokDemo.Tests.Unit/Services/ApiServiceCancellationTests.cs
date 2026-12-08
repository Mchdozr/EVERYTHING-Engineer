using EstokDemo.Shared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class ApiServiceCancellationTests
{
    [Fact]
    public async Task StockAging_ShouldNotWrapOperationCanceledException()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var client = new HttpClient(new CancellationHandler())
        {
            BaseAddress = new Uri("https://api.test")
        };
        var service = new ApiService(client, NullLogger<ApiService>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    service.GetStockAgingPageAsync(cancellationToken: cancellation.Token));
    }

    private sealed class CancellationHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromCanceled<HttpResponseMessage>(
                cancellationToken.IsCancellationRequested
                    ? cancellationToken
                    : new CancellationToken(canceled: true));
    }
}
