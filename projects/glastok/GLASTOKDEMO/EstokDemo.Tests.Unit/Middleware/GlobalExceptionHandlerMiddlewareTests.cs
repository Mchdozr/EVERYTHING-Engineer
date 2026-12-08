using System.Text;
using EstokDemo.API.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace EstokDemo.Tests.Unit.Middleware;

public sealed class GlobalExceptionHandlerMiddlewareTests
{
    [Fact]
    public async Task StartedResponseException_ShouldAbortWithoutAppendingErrorBody()
    {
        var context = new DefaultHttpContext();
        var responseFeature = new StartedResponseFeature();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        var middleware = new GlobalExceptionHandlerMiddleware(
            async _ =>
            {
                await responseFeature.Body.WriteAsync(Encoding.UTF8.GetBytes("csv-prefix"));
                responseFeature.Start();
                throw new InvalidOperationException("stream failed");
            },
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        responseFeature.Body.Position = 0;
        Assert.Equal(
            "csv-prefix",
            await new StreamReader(responseFeature.Body, Encoding.UTF8).ReadToEndAsync());
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task UnexpectedException_ShouldReturn500()
    {
        // GÜV-08: default dal durum kodu atamıyordu → HTTP 200 + gövdede statusCode:500.
        var (status, body) = await InvokeWithException(new NullReferenceException("iç detay"));

        Assert.Equal(StatusCodes.Status500InternalServerError, status);
        Assert.Contains("\"statusCode\":500", body);
        Assert.DoesNotContain("iç detay", body);
    }

    [Fact]
    public async Task OversizedBody_ShouldReturn413()
    {
        var (status, body) = await InvokeWithException(
            new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge));

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, status);
        Assert.Contains("\"statusCode\":413", body);
    }

    [Fact]
    public async Task MalformedRequest_ShouldReturn400()
    {
        var (status, _) = await InvokeWithException(new BadHttpRequestException("Unexpected end of request content."));

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    private static async Task<(int Status, string Body)> InvokeWithException(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw exception,
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEndAsync();
        return (context.Response.StatusCode, body);
    }

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = StatusCodes.Status200OK;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted { get; private set; }

        public void Start() => HasStarted = true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}
