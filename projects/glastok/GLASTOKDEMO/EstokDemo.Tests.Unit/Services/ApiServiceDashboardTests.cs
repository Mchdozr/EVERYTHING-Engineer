using System.Net;
using System.Text;
using EstokDemo.Shared.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class ApiServiceDashboardTests
{
    [Fact]
    public async Task GetDashboardSummaryAsync_ShouldUseSingleSummaryRequestAndDeserializeLists()
    {
        var handler = new RecordingHandler(
            """
            {
              "productCount": 12,
              "recentMovements": [
                {
                  "id": 9,
                  "productName": "Ürün",
                  "warehouseName": "Depo",
                  "movementType": 1,
                  "quantity": 3,
                  "date": "2026-09-01T10:00:00Z"
                }
              ],
              "warehouseMovements": []
            }
            """);
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var service = new ApiService(client);

        var result = await service.GetDashboardSummaryAsync(CancellationToken.None);

        Assert.Equal(12, result.ProductCount);
        Assert.Single(result.RecentMovements!);
        Assert.Empty(result.WarehouseMovements!);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("/api/dashboard/summary", handler.RequestUri?.AbsolutePath);
    }

    private sealed class RecordingHandler(string json) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
