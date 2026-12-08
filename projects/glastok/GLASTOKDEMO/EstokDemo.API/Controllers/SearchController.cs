using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using EstokDemo.API.Security;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
[EnableRateLimiting("SearchRateLimit")]
public class SearchController : ControllerBase
{
    private readonly ISearchService _searchService;
    private readonly ILogger<SearchController> _logger;

    public SearchController(ISearchService searchService, ILogger<SearchController> logger)
    {
        _searchService = searchService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<GlobalSearchResponseDto>> Search(
        [FromQuery] string q,
        [FromQuery] int limit = 5)
    {
        if (!User.HasPermission(p => p.CanUseGlobalSearch))
            return Forbid();

        // Limit cap: leading-wildcard LIKE her tabloda full-table-scan'e dönüşebilir.
        // Üst sınır olmadan limit=10000 göndererek istemci performans saldırısı yapılabilir.
        if (limit < 1 || limit > 50) limit = 5;

        try
        {
            if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            {
                return Ok(new GlobalSearchResponseDto());
            }

            // Üst sınır: çok uzun LIKE pattern'i indekssiz kolonlarda yavaş tarama yaratır.
            const int MaxQueryLength = 100;
            if (q.Length > MaxQueryLength)
            {
                q = q.Substring(0, MaxQueryLength);
            }

            // Entity bazlı view yetkileri JWT permission claim'inden çıkarılıyor.
            // CanUseGlobalSearch açık ama CanViewProducts kapalıysa ürün sonucu boş döner.
            var permissions = new SearchPermissions(
                Products: User.HasPermission(p => p.CanViewProducts),
                Categories: User.HasPermission(p => p.CanViewCategories),
                Warehouses: User.HasPermission(p => p.CanViewWarehouses));

            var results = await _searchService.SearchAsync(q, limit, permissions);
            return Ok(results);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            // GUVENLIK: q kullanici-kontrollu — CRLF stripleyerek log forging onleniyor.
            _logger.LogError(ex, "Search failed for query: {Query}", SanitizeForLog(q, 100));
            return StatusCode(500, "Arama sırasında bir hata oluştu.");
        }
    }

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
