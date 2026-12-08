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
/// Controller for managing product categories.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categoryService;
    private readonly IAuditLogService _auditLogService;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CategoriesController> _logger;
    private readonly CacheOptions _cacheOptions;

    public CategoriesController(
        ICategoryService categoryService,
        IAuditLogService auditLogService,
        IMemoryCache cache,
        IOptions<CacheOptions> cacheOptions,
        ILogger<CategoriesController> logger)
    {
        _categoryService = categoryService;
        _auditLogService = auditLogService;
        _cache = cache;
        _cacheOptions = cacheOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves all categories (cached).
    /// </summary>
    /// <returns>List of all categories</returns>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CategoryDto>>> GetCategories()
    {
        if (!User.HasPermission(p => p.CanViewCategories))
            return Forbid();

        try
        {
            // GetOrCreateAsync atomic — eszamanli istekler ayni factory cagrisini paylasir,
            // cache stampede (N paralel DB sorgusu) onlenir.
            var cachedCategories = await _cache.GetOrCreateAsync(_cacheOptions.CategoryCacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_cacheOptions.AbsoluteExpirationMinutes);
                entry.SlidingExpiration = TimeSpan.FromMinutes(_cacheOptions.SlidingExpirationMinutes);
                return await _categoryService.GetCategoriesAsync();
            });

            return Ok(cachedCategories ?? Enumerable.Empty<CategoryDto>());
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Kategoriler getirilirken hata oluştu");
            return StatusCode(500, "Kategoriler getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Retrieves a single category by ID.
    /// </summary>
    /// <param name="id">The category ID</param>
    /// <returns>The category if found</returns>
    [HttpGet("{id}")]
    public async Task<ActionResult<CategoryDto>> GetCategory(int id)
    {
        if (!User.HasPermission(p => p.CanViewCategories))
            return Forbid();

        try
        {
            var category = await _categoryService.GetCategoryByIdAsync(id);
            
            if (category == null)
            {
                return NotFound();
            }

            return Ok(category);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Kategori getirilirken hata oluştu. Id: {CategoryId}", id);
            return StatusCode(500, "Kategori getirilirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Creates a new category.
    /// </summary>
    /// <param name="createDto">The category creation data</param>
    /// <returns>The created category</returns>
    [HttpPost]
    public async Task<ActionResult<CategoryDto>> CreateCategory([FromBody] CreateCategoryDto createDto)
    {
        if (!User.HasPermission(p => p.CanEditCategories))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var category = await _categoryService.CreateCategoryAsync(createDto);

            _cache.Remove(_cacheOptions.CategoryCacheKey);

            return CreatedAtAction(nameof(GetCategory), new { id = category.Id }, category);
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Kategori oluşturulurken validasyon hatası");
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Kategori oluşturulurken hata oluştu");
            return StatusCode(500, "Kategori oluşturulurken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Updates an existing category.
    /// </summary>
    /// <param name="id">The category ID to update</param>
    /// <param name="updateDto">The category update data</param>
    /// <returns>No content on success</returns>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCategory(int id, UpdateCategoryDto updateDto)
    {
        if (!User.HasPermission(p => p.CanEditCategories))
            return Forbid();

        try
        {
            await _categoryService.UpdateCategoryAsync(id, updateDto);

            _cache.Remove(_cacheOptions.CategoryCacheKey);

            return NoContent();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning(ex, "Kategori güncellenirken validasyon hatası. Id: {CategoryId}", id);
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Kategori güncellenirken hata oluştu. Id: {CategoryId}", id);
            return StatusCode(500, "Kategori güncellenirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Deletes a category (Admin only).
    /// </summary>
    /// <param name="id">The category ID to delete</param>
    /// <param name="reason">Optional reason for deletion</param>
    /// <returns>No content on success</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCategory(int id, [FromQuery] string? reason = null)
    {
        // Silme Edit'ten daha yikim — ayri izin gerekir.
        if (!User.HasPermission(p => p.CanDeleteCategories))
            return Forbid();

        try
        {
            // Get category info before deletion for audit log
            var category = await _categoryService.GetCategoryByIdAsync(id);
            if (category == null)
            {
                return NotFound();
            }

            await _categoryService.DeleteCategoryAsync(id);

            _cache.Remove(_cacheOptions.CategoryCacheKey);

            // Log the deletion
            await _auditLogService.LogDeleteAsync("Category", id, category.Name, reason);

            return NoContent();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Kategori silinirken hata oluştu. Id: {CategoryId}", id);
            return StatusCode(500, "Kategori silinirken bir hata oluştu.");
        }
    }
}

