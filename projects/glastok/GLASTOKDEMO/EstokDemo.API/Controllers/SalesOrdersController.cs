using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using EstokDemo.API.Security;
using EstokDemo.Shared;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SalesOrdersController : ControllerBase
{
    private readonly ISalesOrderService _orderService;
    private readonly ILogger<SalesOrdersController> _logger;

    public SalesOrdersController(ISalesOrderService orderService, ILogger<SalesOrdersController> logger)
    {
        _orderService = orderService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<SalesOrderDto>>> GetOrders(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? status = null,
        [FromQuery] int? customerId = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewSalesOrders))
            return Forbid();

        try
        {
            var result = await _orderService.GetOrdersAsync(
                pageNumber,
                pageSize,
                status,
                customerId,
                cancellationToken);
            if (!CanViewPricing())
            {
                foreach (var o in result.Items)
                    SalesOrderPricingRedactor.Apply(o);
            }
            return Ok(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Siparişler getirilirken hata");
            return StatusCode(500, "Siparişler getirilirken bir hata oluştu.");
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<SalesOrderDto>> GetOrder(
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewSalesOrders))
            return Forbid();

        try
        {
            var order = await _orderService.GetOrderByIdAsync(id, cancellationToken);
            if (order != null && !CanViewPricing())
                SalesOrderPricingRedactor.Apply(order);
            return order == null ? NotFound() : Ok(order);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Sipariş getirilirken hata. Id: {Id}", id);
            return StatusCode(500, "Sipariş getirilirken bir hata oluştu.");
        }
    }

    [HttpPost]
    public async Task<ActionResult<SalesOrderDto>> CreateOrder([FromBody] CreateSalesOrderDto dto)
    {
        if (!User.HasPermission(p => p.CanCreateSalesOrders))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var userId = GetCurrentUserId();
            var order = await _orderService.CreateOrderAsync(dto, userId);
            if (!CanViewPricing())
                SalesOrderPricingRedactor.Apply(order);
            return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, order);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Sipariş oluşturulurken hata");
            return StatusCode(500, "Sipariş oluşturulurken bir hata oluştu.");
        }
    }

    [HttpPut("{id}/confirm")]
    public async Task<IActionResult> ConfirmOrder(int id)
    {
        if (!User.HasPermission(p => p.CanConfirmSalesOrders))
            return Forbid();

        try
        {
            await _orderService.ConfirmOrderAsync(id, GetCurrentUserId());
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning("Sipariş onayı reddedildi. Id: {Id}, Sebep: {Message}", id, ex.Message);
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Sipariş onaylanırken hata. Id: {Id}", id);
            return StatusCode(500, "Sipariş onaylanırken bir hata oluştu.");
        }
    }

    [HttpPut("{id}/fulfillment-status")]
    public async Task<IActionResult> UpdateFulfillmentStatus(int id, [FromBody] UpdateFulfillmentStatusDto dto)
    {
        if (!User.HasPermission(p => p.CanManageSalesOrderFulfillment))
            return Forbid();

        try
        {
            await _orderService.UpdateFulfillmentStatusAsync(id, dto.Status, GetCurrentUserId());
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Sipariş kargo durumu güncellenirken hata. Id: {Id}", id);
            return StatusCode(500, "Sipariş kargo durumu güncellenirken bir hata oluştu.");
        }
    }

    [HttpPut("{id}/cancel")]
    public async Task<IActionResult> CancelOrder(int id)
    {
        if (!User.HasPermission(p => p.CanCancelSalesOrders))
            return Forbid();

        try
        {
            int? ownDraftOnlyUserId = User.IsInRole(Roles.Sales) ? GetCurrentUserId() : null;
            await _orderService.CancelOrderAsync(id, ownDraftOnlyUserId);
            return NoContent();
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Sipariş iptal edilirken hata. Id: {Id}", id);
            return StatusCode(500, "Sipariş iptal edilirken bir hata oluştu.");
        }
    }

    // GÜV-07: depo rolleri sipariş tutarlarını görmez — arayüzdeki (PermissionService) kuralın
    // sunucu karşılığı. Eski şablonla CanViewSalesOrderPricing=true kaydedilmiş depo kullanıcıları da kapsanır.
    private bool CanViewPricing()
        => !User.IsInRole(Roles.Warehouse)
           && !User.IsInRole(Roles.SeniorWarehouse)
           && User.HasPermission(static p => p.CanViewSalesOrderPricing);

    private int GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        return int.TryParse(userIdClaim, out var id) ? id : 0;
    }
}
