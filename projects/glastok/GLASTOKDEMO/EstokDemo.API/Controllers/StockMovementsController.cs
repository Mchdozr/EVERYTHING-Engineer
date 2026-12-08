using EstokDemo.API.Common;
using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Core.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AutoMapper;
using System.Security.Claims;
using EstokDemo.API.Security;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

/// <summary>
/// Controller for managing stock movements (in, out, transfer, adjustment, return).
/// </summary>
[ApiController]
[Route("api/stock-movements")]
[Authorize]
public class StockMovementsController : ControllerBase
{
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IMapper _mapper;
    private readonly ILogger<StockMovementsController> _logger;
    private readonly Application.Services.INotificationService _notificationService;

    public StockMovementsController(
        IStockMovementRepository stockMovementRepository,
        IInventoryService inventoryService,
        IMapper mapper,
        ILogger<StockMovementsController> logger,
        Application.Services.INotificationService notificationService)
    {
        _stockMovementRepository = stockMovementRepository;
        _inventoryService = inventoryService;
        _mapper = mapper;
        _logger = logger;
        _notificationService = notificationService;
    }

    /// <summary>
    /// Retrieves stock movements with filtering and pagination.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResultDto<StockMovementDto>>> GetStockMovements(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] int? productId = null,
        [FromQuery] int? warehouseId = null,
        [FromQuery] string? movementType = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewStockMovements))
        {
            return Forbid();
        }

        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1 || pageSize > 200) pageSize = 50;

        var dateError = DateRangeGuard.Validate(startDate, endDate);
        if (dateError != null) return BadRequest(dateError);

        try
        {
            MovementType? movementTypeEnum = null;
            if (!string.IsNullOrWhiteSpace(movementType)
                && Enum.TryParse<MovementType>(movementType, true, out var parsed))
            {
                movementTypeEnum = parsed;
            }

            var (movements, totalCount) = await _stockMovementRepository.GetPagedAsync(
                pageNumber, pageSize,
                productId, warehouseId, movementTypeEnum, startDate, endDate,
                cancellationToken);

            return Ok(new PagedResultDto<StockMovementDto>
            {
                Items = _mapper.Map<List<StockMovementDto>>(movements),
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stok hareketleri getirilirken hata oluştu");
            return StatusCode(500, "Stok hareketleri getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Retrieves a single stock movement by ID.
    /// </summary>
    /// <param name="id">The stock movement ID</param>
    /// <returns>The stock movement if found</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<StockMovementDto>> GetStockMovement(int id)
    {
        if (!User.HasPermission(p => p.CanViewStockMovements))
        {
            return Forbid();
        }

        try
        {
            var movement = await _stockMovementRepository.GetByIdAsync(id);
            
            if (movement == null)
            {
                return NotFound();
            }

            var movementDto = _mapper.Map<StockMovementDto>(movement);

            return Ok(movementDto);
        }
        catch (NotFoundException ex)
        {
            _logger.LogWarning(ex, "Stok hareketi bulunamadı. Id: {StockMovementId}", id);
            return NotFound(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stok hareketi getirilirken hata oluştu. Id: {StockMovementId}", id);
            return StatusCode(500, "Stok hareketi getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Creates a new stock movement (in, out, transfer, adjustment, or return).
    /// </summary>
    /// <param name="createDto">The stock movement creation data</param>
    /// <returns>The created stock movement</returns>
    [HttpPost]
    public async Task<ActionResult<StockMovementDto>> CreateStockMovement(CreateStockMovementDto createDto)
    {
        if (!User.HasPermission(p => p.CanCreateStockMovements))
        {
            return Forbid();
        }

        try
        {
            // Validation is now handled by FluentValidation (CreateStockMovementDtoValidator)
            // ==================== DOMAIN SERVICE ROUTING ====================
            // Route to appropriate domain service method based on MovementType
            // Extract User ID from JWT token
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            int? userId = userIdClaim != null && int.TryParse(userIdClaim, out var parsedUserId) 
                ? parsedUserId 
                : null;

            StockMovementResult result;

            switch (createDto.MovementType)
            {
                case MovementType.In:
                    result = await _inventoryService.ReceiveStockAsync(
                        createDto.ProductId,
                        createDto.WarehouseId,
                        createDto.Quantity,
                        userId,
                        createDto.Notes);
                    break;

                case MovementType.Out:
                    result = await _inventoryService.IssueStockAsync(
                        createDto.ProductId,
                        createDto.WarehouseId,
                        createDto.Quantity,
                        userId,
                        createDto.Notes);
                    break;

                case MovementType.Transfer:
                    result = await _inventoryService.TransferStockAsync(
                        createDto.ProductId,
                        createDto.WarehouseId, // source warehouse
                        createDto.DestinationWarehouseId!.Value, // destination warehouse
                        createDto.Quantity,
                        userId,
                        createDto.Notes);
                    break;

                case MovementType.Adjustment:
                    // For adjustment, quantity is the actual stock count (physical inventory result)
                    // The difference is calculated within the service
                    result = await _inventoryService.AdjustStockAsync(
                        createDto.ProductId,
                        createDto.WarehouseId,
                        createDto.Quantity, // actualQuantity
                        userId,
                        createDto.Notes);
                    break;

                case MovementType.Return:
                    result = await _inventoryService.ReturnStockAsync(
                        createDto.ProductId,
                        createDto.WarehouseId,
                        createDto.Quantity,
                        userId,
                        createDto.Notes);
                    break;

                default:
                    return BadRequest($"Desteklenmeyen hareket tipi: {createDto.MovementType}");
            }

            // ==================== RESULT HANDLING ====================
            // Result pattern - check success/error status
            if (!result.Success)
            {
                return BadRequest(result.ErrorMessage);
            }

            // Success - fetch the StockMovement record and convert to DTO
            var stockMovement = await _stockMovementRepository.GetByIdAsync(result.StockMovementId!.Value);
            
            if (stockMovement == null)
            {
                return NotFound("Stok hareketi kaydı bulunamadı.");
            }

            // Stok giriş/çıkış bildirimlerini gönder
            if (createDto.MovementType == MovementType.In || createDto.MovementType == MovementType.Out)
            {
                try
                {
                    var productName = stockMovement.Product?.Name ?? $"Ürün #{createDto.ProductId}";
                    var warehouseName = stockMovement.Warehouse?.Name ?? $"Depo #{createDto.WarehouseId}";
                    string? orderNumber = null;
                    if (!string.IsNullOrEmpty(createDto.Notes) && createDto.Notes.Contains("SIP-"))
                    {
                        var match = System.Text.RegularExpressions.Regex.Match(createDto.Notes, @"SIP-\d{4}-\d{5}");
                        if (match.Success) orderNumber = match.Value;
                    }
                    var performedBy = User.FindFirst(ClaimTypes.Name)?.Value
                        ?? User.Identity?.Name
                        ?? "?";
                    await _notificationService.CreateStockMovementNotificationAsync(
                        productName, createDto.Quantity, createDto.MovementType, warehouseName, orderNumber, performedBy,
                        stockMovement.Product?.UnitSymbol);
                }
                catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
                {
                    _logger.LogWarning(ex, "Stok hareket bildirimi gönderilemedi");
                }
            }

            var movementDto = _mapper.Map<StockMovementDto>(stockMovement);

            return CreatedAtAction(nameof(GetStockMovement), new { id = stockMovement.Id }, movementDto);
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Stok hareketi oluşturulurken validasyon hatası");
            return BadRequest(ex.Message);
        }
        catch (NotFoundException ex)
        {
            _logger.LogWarning(ex, "Stok hareketi oluşturulurken varlık bulunamadı");
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Stok hareketi oluşturulurken geçersiz işlem");
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stok hareketi oluşturulurken hata oluştu");
            return StatusCode(500, "Stok hareketi oluşturulurken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Updates a stock movement's notes (only notes can be modified).
    /// </summary>
    /// <param name="id">The stock movement ID</param>
    /// <param name="updateDto">The update data containing notes</param>
    /// <returns>The updated stock movement</returns>
    [HttpPut("{id}")]
    public async Task<ActionResult<StockMovementDto>> UpdateStockMovement(int id, UpdateStockMovementDto updateDto)
    {
        if (!User.HasPermission(p => p.CanCreateStockMovements))
        {
            return Forbid();
        }

        try
        {
            var movement = await _stockMovementRepository.GetByIdAsync(id);

            if (movement == null)
            {
                return NotFound($"Stok hareketi bulunamadı. Id: {id}");
            }

            // Only Notes field can be updated - other changes would compromise data integrity
            movement.Notes = updateDto.Notes;

            await _stockMovementRepository.UpdateAsync(movement);

            // Save changes through UnitOfWork pattern
            var unitOfWork = HttpContext.RequestServices.GetRequiredService<IUnitOfWork>();
            await unitOfWork.SaveChangesAsync();

            var movementDto = _mapper.Map<StockMovementDto>(movement);

            return Ok(movementDto);
        }
        catch (NotFoundException ex)
        {
            _logger.LogWarning(ex, "Stok hareketi güncellenirken varlık bulunamadı. Id: {StockMovementId}", id);
            return NotFound(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Stok hareketi güncellenirken hata oluştu. Id: {StockMovementId}", id);
            return StatusCode(500, "Stok hareketi güncellenirken bir hata oluştu.");
        }
    }

}

