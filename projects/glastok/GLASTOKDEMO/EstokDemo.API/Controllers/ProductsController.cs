using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;
using EstokDemo.API.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using EstokDemo.API.Middleware;
using EstokDemo.Core;

namespace EstokDemo.API.Controllers;

/// <summary>
/// Controller for managing products in the inventory system.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly IAuditLogService _auditLogService;
    private readonly IStockLevelRepository _stockLevelRepository;
    private readonly ISalesOrderRepository _salesOrderRepository;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(
        IProductService productService,
        IAuditLogService auditLogService,
        IStockLevelRepository stockLevelRepository,
        ISalesOrderRepository salesOrderRepository,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _auditLogService = auditLogService;
        _stockLevelRepository = stockLevelRepository;
        _salesOrderRepository = salesOrderRepository;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves a paginated list of products with optional search filtering.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 10)</param>
    /// <param name="searchTerm">Optional search filter for name, code, or barcode</param>
    /// <returns>Paginated product results</returns>
    [HttpGet]
    [EnableRateLimiting("SearchRateLimit")]
    public async Task<ActionResult<PagedResultDto<ProductDto>>> GetProducts(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? searchTerm = null)
    {
        if (!User.HasPermission(p => p.CanViewProducts))
            return Forbid();

        try
        {
            var result = await _productService.GetProductsAsync(pageNumber, pageSize, searchTerm);
            return Ok(result);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, 
                "Products retrieval failed. PageNumber: {PageNumber}, PageSize: {PageSize}, SearchTerm: {SearchTerm}",
                pageNumber, pageSize, searchTerm);
            return StatusCode(500, "Ürünler getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Retrieves a single product by its ID.
    /// </summary>
    /// <param name="id">The product ID</param>
    /// <returns>The product if found</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<ProductDto>> GetProduct(int id)
    {
        if (!User.HasPermission(p => p.CanViewProducts))
            return Forbid();

        try
        {
            var product = await _productService.GetProductByIdAsync(id);
            if (product == null)
            {
                return NotFound();
            }
            return Ok(product);
        }
        catch (NotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Product retrieval failed. ProductId: {ProductId}", id);
            return StatusCode(500, "Ürün getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Searches products by name, code, or barcode.
    /// </summary>
    /// <param name="searchTerm">The search term to match</param>
    /// <returns>List of matching products</returns>
    [HttpGet("search")]
    [EnableRateLimiting("SearchRateLimit")]
    public async Task<ActionResult<IEnumerable<ProductDto>>> SearchProducts(
        [FromQuery] string searchTerm,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewProducts))
            return Forbid();

        try
        {
            var products = await _productService.SearchProductsAsync(
                searchTerm,
                Math.Min(pageSize, 50),
                cancellationToken);
            return Ok(products);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            // GUVENLIK: Kullanici girdisi log'a yazilirken CRLF stripleniyor (log forging onlemi),
            // ayrica truncate ediliyor ki saldirgan log hacmini sismeye zorlamasin.
            var sanitizedSearchTerm = SanitizeForLog(searchTerm, 100);
            _logger.LogError(ex, "Product search failed. SearchTerm: {SearchTerm}", sanitizedSearchTerm);
            return StatusCode(500, "Ürün arama sırasında bir hata oluştu.");
        }
    }

    /// <summary>
    /// Retrieves a product by its barcode.
    /// </summary>
    /// <param name="barcode">The product barcode</param>
    /// <returns>The product if found</returns>
    [HttpGet("barcode/{barcode}")]
    public async Task<ActionResult<ProductDto>> GetProductByBarcode(string barcode)
    {
        if (!User.HasPermission(p => p.CanViewProducts))
            return Forbid();

        try
        {
            var product = await _productService.GetProductByBarcodeAsync(barcode);
            if (product == null)
            {
                return NotFound();
            }
            return Ok(product);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            // GUVENLIK: Barcode da kullanici-kontrollu — CRLF stripleniyor.
            var sanitizedBarcode = SanitizeForLog(barcode, 64);
            _logger.LogError(ex, "Product retrieval by barcode failed. Barcode: {Barcode}", sanitizedBarcode);
            return StatusCode(500, "Ürün getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Creates a new product.
    /// </summary>
    /// <param name="createDto">The product creation data</param>
    /// <returns>The created product</returns>
    [HttpPost]
    public async Task<ActionResult<ProductDto>> CreateProduct(CreateProductDto createDto)
    {
        if (!User.HasPermission(p => p.CanEditProducts))
            return Forbid();

        try
        {
            var product = await _productService.CreateProductAsync(createDto);
            return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, product);
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Product creation validation failed");
            return BadRequest(ex.Message);
        }
        catch (NotFoundException ex)
        {
            _logger.LogWarning(ex, "Product creation failed - entity not found");
            return NotFound(ex.Message);
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning(ex, "Product creation validation failed");
            return BadRequest(ex.Message);
        }
        catch (DbUpdateException ex)
        {
            // Unique-constraint / FK ihlalleri 409 Conflict — 500 yanlistir.
            _logger.LogWarning(ex, "Database update conflict during product creation");
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Veritabanı çakışması",
                Detail = "Ürün oluşturulurken bir veritabanı çakışması yaşandı (örn. mükerrer kod)."
            });
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Product creation failed");
            return StatusCode(500, "Ürün oluşturulurken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Updates an existing product.
    /// </summary>
    /// <param name="id">The product ID to update</param>
    /// <param name="updateDto">The product update data</param>
    /// <returns>No content on success</returns>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateProduct(int id, UpdateProductDto updateDto)
    {
        if (!User.HasPermission(p => p.CanEditProducts))
            return Forbid();

        try
        {
            await _productService.UpdateProductAsync(id, updateDto);
            return NoContent();
        }
        catch (NotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (ValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Product update failed. ProductId: {ProductId}", id);
            return StatusCode(500, "Ürün güncellenirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Deletes a product (Admin only).
    /// </summary>
    /// <param name="id">The product ID to delete</param>
    /// <param name="reason">Optional reason for deletion</param>
    /// <returns>No content on success</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id, [FromQuery] string? reason = null)
    {
        if (!User.HasPermission(p => p.CanDeleteProducts))
            return Forbid();

        try
        {
            // Get product info before deletion for audit log
            var product = await _productService.GetProductByIdAsync(id);
            if (product == null)
            {
                return NotFound("Ürün bulunamadı.");
            }

            await _productService.DeleteProductAsync(id, reason);

            // Log the deletion
            await _auditLogService.LogDeleteAsync("Product", id, product.Name, reason);

            return NoContent();
        }
        catch (NotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Product deletion failed. ProductId: {ProductId}", id);
            return StatusCode(500, "Ürün silinirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Gets stock levels for a product across all warehouses.
    /// </summary>
    /// <param name="id">The product ID</param>
    /// <returns>List of stock levels with warehouse information</returns>
    [HttpGet("{id}/stock-levels")]
    public async Task<ActionResult<IEnumerable<ProductStockLevelDto>>> GetProductStockLevels(
        int id,
        [FromQuery] int? excludeSalesOrderId = null)
    {
        if (!User.HasPermission(p => p.CanViewProducts))
            return Forbid();

        try
        {
            var stockLevels = await _stockLevelRepository.GetByProductIdAsync(id);
            var pendingDraftByWarehouse =
                await _salesOrderRepository.GetPendingDraftQuantitiesByWarehouseForProductAsync(id, excludeSalesOrderId);

            var result = stockLevels.Select(sl =>
            {
                var pending = pendingDraftByWarehouse.TryGetValue(sl.WarehouseId, out var pd) ? pd : 0;
                var available = sl.AvailableQuantity;
                var effective = Math.Max(0, available - pending);
                var min = sl.Product?.MinStockLevel ?? 0;
                return new ProductStockLevelDto
                {
                    WarehouseId = sl.WarehouseId,
                    WarehouseName = sl.Warehouse?.Name ?? "Bilinmiyor",
                    Quantity = sl.Quantity,
                    ReservedQuantity = sl.ReservedQuantity,
                    AvailableQuantity = available,
                    PendingDraftQuantity = pending,
                    EffectiveAvailableQuantity = effective,
                    MinStockLevel = min,
                    IsLowStock = StockThreshold.IsLow(effective, min)
                };
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Failed to get stock levels for product. ProductId: {ProductId}", id);
            return StatusCode(500, "Stok bilgisi getirilirken bir hata oluştu.");
        }
    }

    // GUVENLIK: Kullanici-kontrollu string'leri ILogger'a yazmadan once CRLF/tab gibi
    // kontrol karakterlerini stripler ve max uzunlukla truncate eder. Boylece duz-text
    // log sink'lerinde log forging (CRLF injection) yapilamaz, ve saldirgan unbounded
    // payload ile log volume DoS uretemiez.
    private static string? SanitizeForLog(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var span = value.AsSpan();
        if (span.Length > maxLength) span = span[..maxLength];
        var buffer = new char[span.Length];
        for (int i = 0; i < span.Length; i++)
        {
            var c = span[i];
            buffer[i] = (c == '\r' || c == '\n' || c == '\t' || char.IsControl(c)) ? '?' : c;
        }
        return new string(buffer);
    }
}

