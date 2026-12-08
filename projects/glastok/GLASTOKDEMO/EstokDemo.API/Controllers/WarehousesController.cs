using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using EstokDemo.API.Options;
using EstokDemo.API.Security;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

/// <summary>
/// Controller for managing warehouses.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class WarehousesController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;
    private readonly IAuditLogService _auditLogService;
    private readonly IMemoryCache _cache;
    private readonly ILogger<WarehousesController> _logger;
    private readonly CacheOptions _cacheOptions;

    // CONCURRENCY: IMemoryCache.GetOrCreateAsync is NOT atomic — concurrent
    // requests whose check finds the key missing all execute the factory in
    // parallel and slam the DB. This single-slot semaphore serializes the
    // factory call for the warehouse list. Static so all controller instances
    // (transient-scoped) share the gate; the cache itself is the source of truth.
    private static readonly SemaphoreSlim _warehouseCacheGate = new(1, 1);

    public WarehousesController(
        IWarehouseService warehouseService,
        IAuditLogService auditLogService,
        IMemoryCache cache,
        IOptions<CacheOptions> cacheOptions,
        ILogger<WarehousesController> logger)
    {
        _warehouseService = warehouseService;
        _auditLogService = auditLogService;
        _cache = cache;
        _cacheOptions = cacheOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves all warehouses (cached).
    /// </summary>
    /// <returns>List of all warehouses</returns>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<WarehouseDto>>> GetWarehouses()
    {
        if (!User.HasPermission(p => p.CanViewWarehouses))
            return Forbid();

        try
        {
            // STAMPEDE-FIX: double-check with semaphore — only one factory call
            // hits the DB even when many concurrent requests find the cache missing.
            if (_cache.TryGetValue(_cacheOptions.WarehouseCacheKey,
                    out IEnumerable<WarehouseDto>? warehousesEarly)
                && warehousesEarly != null)
            {
                return Ok(warehousesEarly);
            }

            await _warehouseCacheGate.WaitAsync();
            try
            {
                if (_cache.TryGetValue(_cacheOptions.WarehouseCacheKey,
                        out IEnumerable<WarehouseDto>? warehouses)
                    && warehouses != null)
                {
                    return Ok(warehouses);
                }

                warehouses = await _warehouseService.GetWarehousesAsync();
                _cache.Set(_cacheOptions.WarehouseCacheKey, warehouses, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_cacheOptions.AbsoluteExpirationMinutes),
                    SlidingExpiration = TimeSpan.FromMinutes(_cacheOptions.SlidingExpirationMinutes)
                });
                return Ok(warehouses);
            }
            finally
            {
                _warehouseCacheGate.Release();
            }
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Depolar getirilirken hata oluştu");
            return StatusCode(500, "Depolar getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Retrieves a single warehouse by ID.
    /// </summary>
    /// <param name="id">The warehouse ID</param>
    /// <returns>The warehouse if found</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<WarehouseDto>> GetWarehouse(int id)
    {
        if (!User.HasPermission(p => p.CanViewWarehouses))
            return Forbid();

        try
        {
            var warehouse = await _warehouseService.GetWarehouseByIdAsync(id);
            
            if (warehouse == null)
            {
                return NotFound();
            }

            return Ok(warehouse);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Depo getirilirken hata oluştu. Id: {WarehouseId}", id);
            return StatusCode(500, "Depo getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Creates a new warehouse.
    /// </summary>
    /// <param name="createDto">The warehouse creation data</param>
    /// <returns>The created warehouse</returns>
    [HttpPost]
    public async Task<ActionResult<WarehouseDto>> CreateWarehouse(CreateWarehouseDto createDto)
    {
        if (!User.HasPermission(p => p.CanEditWarehouses))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var warehouse = await _warehouseService.CreateWarehouseAsync(createDto);

            _cache.Remove(_cacheOptions.WarehouseCacheKey);

            return CreatedAtAction(nameof(GetWarehouse), new { id = warehouse.Id }, warehouse);
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Depo oluşturulurken validasyon hatası");
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Depo oluşturulurken hata oluştu");
            return StatusCode(500, "Depo oluşturulurken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Updates an existing warehouse.
    /// </summary>
    /// <param name="id">The warehouse ID to update</param>
    /// <param name="updateDto">The warehouse update data</param>
    /// <returns>No content on success</returns>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateWarehouse(int id, UpdateWarehouseDto updateDto)
    {
        if (!User.HasPermission(p => p.CanEditWarehouses))
            return Forbid();

        try
        {
            await _warehouseService.UpdateWarehouseAsync(id, updateDto);

            _cache.Remove(_cacheOptions.WarehouseCacheKey);

            return NoContent();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Depo güncellenirken validasyon hatası. Id: {WarehouseId}", id);
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Depo güncellenirken hata oluştu. Id: {WarehouseId}", id);
            return StatusCode(500, "Depo güncellenirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Deletes a warehouse (Admin only).
    /// </summary>
    /// <param name="id">The warehouse ID to delete</param>
    /// <param name="reason">Optional reason for deletion</param>
    /// <returns>No content on success</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteWarehouse(int id, [FromQuery] string? reason = null)
    {
        if (!User.HasPermission(p => p.CanDeleteWarehouses))
            return Forbid();

        try
        {
            // Get warehouse info before deletion for audit log
            var warehouse = await _warehouseService.GetWarehouseByIdAsync(id);
            if (warehouse == null)
            {
                return NotFound();
            }

            await _warehouseService.DeleteWarehouseAsync(id);

            _cache.Remove(_cacheOptions.WarehouseCacheKey);

            // Log the deletion
            await _auditLogService.LogDeleteAsync("Warehouse", id, warehouse.Name, reason);

            return NoContent();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Depo silinirken hata oluştu. Id: {WarehouseId}", id);
            return StatusCode(500, "Depo silinirken bir hata oluştu.");
        }
    }
}

