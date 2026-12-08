using System.Net;
using System.Text;
using EstokDemo.Blazor.Services;
using EstokDemo.Shared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// UI-07 — API'nin 4xx/5xx mesajı arayüze taşınmalı; HTTP yanıtı "Sunucuya ulaşılamadı" sayılmamalı.
/// </summary>
public sealed class ApiErrorMessageTests
{
    private static HttpResponseMessage Response(HttpStatusCode status, string body, string mediaType = "application/json")
        => new(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    [Theory]
    [InlineData("{\"statusCode\":400,\"message\":\"Yetersiz stok: Led Panel\"}", "Yetersiz stok: Led Panel")]
    [InlineData("{\"code\":\"X\",\"message\":\"Rapor oluşturulamadı.\"}", "Rapor oluşturulamadı.")]
    [InlineData("{\"title\":\"One or more validation errors occurred.\",\"errors\":{\"Name\":[\"Ad zorunludur.\"]}}", "Ad zorunludur.")]
    [InlineData("\"Sadece taslak faturalar kesilebilir.\"", "Sadece taslak faturalar kesilebilir.")]
    public async Task ReadMessage_UnderstandsApiBodies(string body, string expected)
    {
        Assert.Equal(expected, await ApiErrors.ReadMessageAsync(Response(HttpStatusCode.BadRequest, body)));
    }

    [Fact]
    public async Task ReadMessage_PlainTextAndHtml()
    {
        Assert.Equal("Kategori seçin.", await ApiErrors.ReadMessageAsync(Response(HttpStatusCode.BadRequest, "Kategori seçin.", "text/plain")));
        Assert.Null(await ApiErrors.ReadMessageAsync(Response(HttpStatusCode.BadGateway, "<html>502</html>", "text/html")));
    }

    [Fact]
    public async Task EmptyTooManyRequests_GetsTurkishDefault()
    {
        var ex = await ApiErrors.CreateAsync(new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Contains("Çok fazla istek", ex.Message);
    }

    [Fact]
    public async Task UiErrorHelper_ShowsApiMessage_NotNetworkError()
    {
        var api = await ApiErrors.CreateAsync(Response(HttpStatusCode.BadRequest, "{\"statusCode\":400,\"message\":\"Yetersiz stok: Led Panel\"}"));
        // ApiService çoğu yerde HttpRequestException'ı kendi mesajıyla sarıyor.
        var wrapped = new Exception($"Fatura kesilemedi: {api.Message}", api);

        var text = new UiErrorHelper(NullLogger<UiErrorHelper>.Instance).Format(wrapped, new LocalizationService(), "test");

        Assert.Contains("Yetersiz stok: Led Panel", text);
        Assert.DoesNotContain("ulaşılamadı", text);
    }

    [Fact]
    public void UiErrorHelper_RealConnectionFailure_IsStillNetworkError()
    {
        var text = new UiErrorHelper(NullLogger<UiErrorHelper>.Instance)
            .Format(new HttpRequestException("Connection refused (api:8080)"), new LocalizationService(), "test");

        Assert.Contains("ulaşılamadı", text);
    }
}
