using System.Security.Claims;
using System.Text;
using EstokDemo.API.Controllers;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Interfaces;
using EstokDemo.Core.Interfaces;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Controllers;

public sealed class ReportsControllerPagingTests
{
    [Fact]
    public async Task SalesTrends_ShouldRejectRangeOver366Days()
    {
        var movements = new Mock<IStockMovementReportRepository>();
        var controller = CreateController(movements: movements);

        var result = await controller.GetSalesTrends(
            new DateTime(2025, 1, 1),
            new DateTime(2026, 1, 3),
            cancellationToken: CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        movements.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LowStock_ShouldPassPagingWarehouseAndCancellation()
    {
        var reports = new Mock<IStockLevelReportRepository>();
        using var cancellation = new CancellationTokenSource();
        reports.Setup(repository => repository.GetLowStockAsync(
                3, 25, 7, "ürün", cancellation.Token))
            .ReturnsAsync(new PagedResultDto<LowStockReportDto>
            {
                PageNumber = 3,
                PageSize = 25,
                TotalCount = 60
            });
        var controller = CreateController(levels: reports, cancellationToken: cancellation.Token);

        var result = await controller.GetLowStock(3, 25, 7, "ürün", cancellation.Token);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<PagedResultDto<LowStockReportDto>>(ok.Value);
        Assert.Equal(25, page.PageSize);
        reports.VerifyAll();
    }

    [Fact]
    public async Task ExportFailureAfterResponseStarted_ShouldAbortWithoutWritingErrorPayload()
    {
        var reports = new Mock<IStockLevelReportRepository>();
        reports.Setup(repository => repository.StreamStockLevelsAsync(
                null,
                null,
                It.IsAny<CancellationToken>()))
            .Returns(ThrowAfterFirstRow());
        var controller = CreateController(levels: reports);
        var responseFeature = new TrackingResponseFeature();
        controller.HttpContext.Features.Set<IHttpResponseFeature>(responseFeature);
        controller.HttpContext.Features.Set<IHttpResponseBodyFeature>(
            new StreamResponseBodyFeature(responseFeature.Body));

        var result = await controller.ExportStockLevels();

        Assert.IsType<EmptyResult>(result);
        responseFeature.Body.Position = 0;
        var body = await new StreamReader(responseFeature.Body, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("P-1", body);
        Assert.DoesNotContain("statusCode", body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(StatusCodes.Status200OK, responseFeature.StatusCode);
    }

    [Fact]
    public async Task ExportWithoutExportPermission_ShouldForbid()
    {
        // GÜV-06: CSV dışa aktarma yalnızca CanViewReports'a bakıyordu; CanExportReports da gerekli.
        var levels = new Mock<IStockLevelReportRepository>(MockBehavior.Strict);
        var controller = CreateController(levels: levels, canExport: false);

        var result = await controller.ExportStockLevels();

        Assert.IsType<ForbidResult>(result);
    }

    private static ReportsController CreateController(
        Mock<IStockMovementReportRepository>? movements = null,
        Mock<IStockLevelReportRepository>? levels = null,
        CancellationToken cancellationToken = default,
        bool canExport = true)
    {
        var permissions = new UserPermissionsDto
        {
            CanViewReports = true,
            CanViewAdvancedReports = true,
            CanExportReports = canExport
        };
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "tester"),
            new Claim("permissions", System.Text.Json.JsonSerializer.Serialize(permissions))
        ], "test");

        return new ReportsController(
            Mock.Of<IStockLevelRepository>(),
            Mock.Of<IProductRepository>(),
            Mock.Of<IWarehouseRepository>(),
            Mock.Of<IStockMovementRepository>(),
            levels?.Object ?? Mock.Of<IStockLevelReportRepository>(),
            movements?.Object ?? Mock.Of<IStockMovementReportRepository>(),
            NullLogger<ReportsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity),
                    RequestAborted = cancellationToken
                }
            }
        };
    }

    private static async IAsyncEnumerable<StockReportDto> ThrowAfterFirstRow()
    {
        yield return new StockReportDto
        {
            ProductId = 1,
            ProductCode = "P-1",
            ProductName = "Ürün",
            WarehouseName = "Depo"
        };
        await Task.Yield();
        throw new InvalidOperationException("stream failed");
    }

    private sealed class TrackingResponseFeature : IHttpResponseFeature
    {
        private readonly MemoryStream stream = new();

        public TrackingResponseFeature()
        {
            Body = new StartTrackingStream(stream, () => HasStarted = true);
        }

        public int StatusCode { get; set; } = StatusCodes.Status200OK;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; }
        public bool HasStarted { get; private set; }
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    private sealed class StartTrackingStream(Stream inner, Action onWrite) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) =>
            inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count)
        {
            onWrite();
            inner.Write(buffer, offset, count);
        }
        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            onWrite();
            return inner.WriteAsync(buffer, cancellationToken);
        }
    }
}
