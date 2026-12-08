using System.ComponentModel.DataAnnotations;
using EstokDemo.API.Common;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Interfaces;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using EstokDemo.API.Security;
using System.Text;
using EstokDemo.API.Middleware;
using EstokDemo.Core;

namespace EstokDemo.API.Controllers;

/// <summary>
/// Controller for generating inventory and sales reports.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
[EnableRateLimiting("ReportRateLimit")]
public class ReportsController : ControllerBase
{
    private readonly IStockLevelRepository _stockLevelRepository;
    private readonly IProductRepository _productRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IStockLevelReportRepository _stockLevelReportRepository;
    private readonly IStockMovementReportRepository _stockMovementReportRepository;
    private readonly ILogger<ReportsController> _logger;

    // Pagination constants
    private const int MaxPageSize = 200;
    private const int DefaultPageSize = 50;

    // Stock aging threshold constants
    private const int NewStockDays = 30;
    private const int MediumStockDays = 90;
    private const int OldStockDays = 180;

    public ReportsController(
        IStockLevelRepository stockLevelRepository,
        IProductRepository productRepository,
        IWarehouseRepository warehouseRepository,
        IStockMovementRepository stockMovementRepository,
        IStockLevelReportRepository stockLevelReportRepository,
        IStockMovementReportRepository stockMovementReportRepository,
        ILogger<ReportsController> logger)
    {
        _stockLevelRepository = stockLevelRepository;
        _productRepository = productRepository;
        _warehouseRepository = warehouseRepository;
        _stockMovementRepository = stockMovementRepository;
        _stockLevelReportRepository = stockLevelReportRepository;
        _stockMovementReportRepository = stockMovementReportRepository;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves paginated stock levels across all warehouses.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 50, max: 200)</param>
    /// <returns>Paginated stock level report</returns>
    [HttpGet("stock-levels")]
    public async Task<ActionResult<PagedResultDto<StockReportDto>>> GetStockLevels(
        [FromQuery][Range(1, int.MaxValue)] int pageNumber = 1,
        [FromQuery][Range(1, 200)] int pageSize = 50,
        [FromQuery] int? warehouseId = null,
        [FromQuery][StringLength(100)] string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewReports))
            return Forbid();

        try
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = DefaultPageSize;
            if (pageSize > MaxPageSize) pageSize = MaxPageSize;

            return Ok(await _stockLevelReportRepository.GetStockLevelsAsync(
                pageNumber, pageSize, warehouseId, search, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            // OCE'i yutma — global middleware client-cancel olarak ele alsin.
            _logger.LogError(ex, "Stock levels report generation failed");
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    [HttpGet("stock-levels/export")]
    public async Task<IActionResult> ExportStockLevels(
        [FromQuery] int? warehouseId = null,
        [FromQuery][StringLength(100)] string? search = null,
        CancellationToken cancellationToken = default)
    {
        // GÜV-06: dışa aktarma ayrı bir izin; yalnızca CanViewReports'a bakılıyordu.
        if (!User.HasPermission(p => p.CanViewReports && p.CanExportReports))
            return Forbid();

        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition =
            $"attachment; filename=\"stok-raporu-{DateTime.UtcNow:yyyyMMdd}.csv\"";

        try
        {
            await using var writer = new StreamWriter(
                Response.Body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
            await writer.WriteLineAsync(
                "Ürün Kodu,Ürün Adı,Depo,Miktar,Minimum Stok,Düşük Stok".AsMemory(),
                cancellationToken);

            await foreach (var row in _stockLevelReportRepository.StreamStockLevelsAsync(
                warehouseId, search, cancellationToken))
            {
                var line = string.Join(',',
                    CsvCellEncoder.Encode(row.ProductCode),
                    CsvCellEncoder.Encode(row.ProductName),
                    CsvCellEncoder.Encode(row.WarehouseName),
                    row.Quantity,
                    row.MinStockLevel,
                    row.IsLowStock ? "Evet" : "Hayır");
                await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
            }

            await writer.FlushAsync(cancellationToken);
            return new EmptyResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("Stock levels CSV export cancelled");
            return new EmptyResult();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stock levels CSV export failed");
            if (Response.HasStarted)
            {
                HttpContext.Abort();
                return new EmptyResult();
            }

            return StatusCode(
                StatusCodes.Status500InternalServerError,
                ErrorResponseDto.InternalError("Rapor dışa aktarılırken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves products with stock below minimum threshold.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 50, max: 200)</param>
    /// <returns>Paginated low stock report</returns>
    [HttpGet("low-stock")]
    public async Task<ActionResult<PagedResultDto<LowStockReportDto>>> GetLowStock(
        [FromQuery][Range(1, int.MaxValue)] int pageNumber = 1,
        [FromQuery][Range(1, 200)] int pageSize = 50,
        [FromQuery] int? warehouseId = null,
        [FromQuery][StringLength(100)] string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewReports))
            return Forbid();

        try
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = DefaultPageSize;
            if (pageSize > MaxPageSize) pageSize = MaxPageSize;

            return Ok(await _stockLevelReportRepository.GetLowStockAsync(
                pageNumber, pageSize, warehouseId, search, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Low stock report generation failed");
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves detailed report for a specific product.
    /// </summary>
    /// <param name="id">The product ID</param>
    /// <returns>Product report with stock levels per warehouse</returns>
    [HttpGet("product/{id}")]
    public async Task<ActionResult<object>> GetProductReport(int id)
    {
        if (!User.HasPermission(p => p.CanViewReports))
            return Forbid();

        try
        {
            var product = await _productRepository.GetByIdAsync(id);
            if (product == null)
            {
                return NotFound();
            }

            var stockLevels = await _stockLevelRepository.GetByProductIdAsync(id);

            return Ok(new
            {
                Product = new
                {
                    product.Id,
                    Code = product.Code.Value,
                    product.Name,
                    UnitPrice = product.UnitPrice.Amount,
                    product.MinStockLevel,
                    product.StockQuantity
                },
                StockLevels = stockLevels.Select(sl => new
                {
                    sl.WarehouseId,
                    WarehouseName = sl.Warehouse?.Name,
                    sl.Quantity,
                    IsLowStock = StockThreshold.IsLow(sl.Quantity, product.MinStockLevel)
                })
            });
        }
        catch (NotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Product report generation failed. ProductId: {ProductId}", id);
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves daily sales trends (one row per Turkey calendar day) within a date range.
    /// </summary>
    /// <param name="startDate">First day (defaults to the last <paramref name="days"/> days)</param>
    /// <param name="endDate">Last day, inclusive (defaults to today in Turkey)</param>
    /// <param name="days">Number of days including today if dates not specified (default: 30)</param>
    /// <returns>Daily totals, at most 366 rows</returns>
    [HttpGet("sales-trends")]
    public async Task<ActionResult<IEnumerable<SalesTrendReportDto>>> GetSalesTrends(
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery][Range(1, 366)] int days = 30,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewAdvancedReports))
            return Forbid();

        var dateError = DateRangeGuard.Validate(startDate, endDate);
        if (dateError != null) return BadRequest(ErrorResponseDto.ValidationError(dateError));

        try
        {
            // FON-11: tarihler Türkiye takvim günüdür; varsayılan aralık bugün dahil son `days` gün.
            var end = (endDate ?? TurkeyTime.TodayForReports).Date;
            var start = (startDate ?? end.AddDays(-(days - 1))).Date;
            var rangeError = DateRangeGuard.ValidateMaximumSpan(start, end, 366);
            if (rangeError != null)
                return BadRequest(ErrorResponseDto.ValidationError(rangeError));

            // Batch 6 fix#9 — strict '>' kullan: aynı gün (start == end) geçerli bir aralıktır.
            if (start > end)
            {
                return BadRequest(ErrorResponseDto.ValidationError("Başlangıç tarihi bitiş tarihinden önce olmalıdır."));
            }

            // PRF-04: gün başına tek satır (en fazla 366).
            var trends = await _stockMovementReportRepository.GetSalesTrendsAsync(
                start, end, cancellationToken);

            return Ok(trends);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex,
                "Sales trends report generation failed. StartDate: {StartDate}, EndDate: {EndDate}, Days: {Days}",
                startDate, endDate, days);
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves top selling products within a date range.
    /// </summary>
    /// <param name="top">Number of products to return (default: 10)</param>
    /// <param name="startDate">First day (defaults to the last 30 days)</param>
    /// <param name="endDate">Last day, inclusive (defaults to today in Turkey)</param>
    /// <returns>Top selling products list</returns>
    [HttpGet("top-selling")]
    public async Task<ActionResult<IEnumerable<TopSellingProductDto>>> GetTopSellingProducts(
        [FromQuery][Range(1, 100)] int top = 10,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewAdvancedReports))
            return Forbid();

        var dateError = DateRangeGuard.Validate(startDate, endDate);
        if (dateError != null) return BadRequest(ErrorResponseDto.ValidationError(dateError));

        try
        {
            // FON-11: tarihler Türkiye takvim günüdür; varsayılan aralık bugün dahil son 30 gün.
            var end = (endDate ?? TurkeyTime.TodayForReports).Date;
            var start = (startDate ?? end.AddDays(-29)).Date;
            var rangeError = DateRangeGuard.ValidateMaximumSpan(start, end, 366);
            if (rangeError != null)
                return BadRequest(ErrorResponseDto.ValidationError(rangeError));

            // Batch 6 fix#9 (tutarlılık) — aynı-gün aralığına izin ver (strict '>').
            if (start > end)
            {
                return BadRequest(ErrorResponseDto.ValidationError("Başlangıç tarihi bitiş tarihinden önce olmalıdır."));
            }

            // Database'de filtreleme ve aggregation
            var topProducts = await _stockMovementReportRepository.GetTopSellingProductsAsync(
                start, end, top, cancellationToken);

            return Ok(topProducts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex,
                "Top selling products report generation failed. Top: {Top}, StartDate: {StartDate}, EndDate: {EndDate}",
                top, startDate, endDate);
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves profitability report for products.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 50, max: 200)</param>
    /// <returns>Paginated profitability report</returns>
    [HttpGet("profitability")]
    public async Task<ActionResult<PagedResultDto<ProfitabilityReportDto>>> GetProfitabilityReport(
        [FromQuery][Range(1, int.MaxValue)] int pageNumber = 1,
        [FromQuery][Range(1, 200)] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewAdvancedReports))
            return Forbid();

        try
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = DefaultPageSize;
            if (pageSize > MaxPageSize) pageSize = MaxPageSize;

            return Ok(await _stockMovementReportRepository.GetProfitabilityReportAsync(
                pageNumber, pageSize, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Profitability report generation failed");
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }

    /// <summary>
    /// Retrieves stock aging report showing how long products have been in inventory.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 50, max: 200)</param>
    /// <returns>Paginated stock aging report</returns>
    [HttpGet("stock-aging")]
    public async Task<ActionResult<PagedResultDto<StockAgingReportDto>>> GetStockAgingReport(
        [FromQuery][Range(1, int.MaxValue)] int pageNumber = 1,
        [FromQuery][Range(1, 200)] int pageSize = 50,
        [FromQuery] int? warehouseId = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewAdvancedReports))
            return Forbid();

        try
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageSize < 1) pageSize = DefaultPageSize;
            if (pageSize > MaxPageSize) pageSize = MaxPageSize;

            return Ok(await _stockLevelReportRepository.GetStockAgingReportAsync(
                pageNumber, pageSize, NewStockDays, MediumStockDays, OldStockDays,
                warehouseId, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stock aging report generation failed");
            return StatusCode(500, ErrorResponseDto.InternalError("Rapor oluşturulurken bir hata oluştu."));
        }
    }
}

