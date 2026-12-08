using EstokDemo.API.Security;
using EstokDemo.API.Services;
using EstokDemo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Admin)]
[EnableRateLimiting("ScraperRateLimit")]
public class ScraperController : ControllerBase
{
    private readonly LedarabulScraperService _scraperService;
    private readonly IUrlValidationService _urlValidationService;
    private readonly ILogger<ScraperController> _logger;

    public ScraperController(
        LedarabulScraperService scraperService,
        IUrlValidationService urlValidationService,
        ILogger<ScraperController> logger)
    {
        _scraperService = scraperService;
        _urlValidationService = urlValidationService;
        _logger = logger;
    }

    [HttpGet("ledarabul/preview")]
    public async Task<ActionResult<object>> PreviewLedarabul([FromQuery] string url)
    {
        // Preview ve import simetrik olmali — kisitlanmis admin (CanImportData
        // izni revoke edilmis) preview ile scraper ciktisini hasat etmesin.
        if (!User.HasPermission(p => p.CanImportData))
            return Forbid();

        if (string.IsNullOrEmpty(url))
        {
            return BadRequest("URL parametresi gereklidir.");
        }

        // Defense-in-depth: scraper service de kontrol ediyor ama controller'da
        // erken red ile gereksiz servis invocation ve loglama maliyetini önle.
        var (isValid, urlError) = await _urlValidationService.ValidateUrlAsync(url);
        if (!isValid)
            return BadRequest(urlError ?? "Geçersiz URL.");

        try
        {
            var products = await _scraperService.ScrapeProductsAsync(url);
            return Ok(new
            {
                Success = true,
                Products = products,
                Count = products.Count,
                Message = $"{products.Count} ürün bulundu."
            });
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Preview hatası");
            return StatusCode(500, new
            {
                Success = false,
                Message = "Ürünler çekilirken hata oluştu."
            });
        }
    }

    [HttpPost("ledarabul/import")]
    public async Task<ActionResult<object>> ImportFromLedarabul(
        [FromBody] ImportRequest request)
    {
        // Admin rolu sart ama yetersiz — kisitlanmis admin'in CanImportData izni revoke edilebilir.
        if (!User.HasPermission(p => p.CanImportData))
            return Forbid();

        if (string.IsNullOrEmpty(request.Url))
        {
            return BadRequest("URL gereklidir.");
        }

        if (request.CategoryId <= 0)
        {
            return BadRequest("CategoryId 0'dan büyük olmalıdır.");
        }

        // Defense-in-depth — scraper service tekrar kontrol ediyor.
        var (isValid, urlError) = await _urlValidationService.ValidateUrlAsync(request.Url);
        if (!isValid)
            return BadRequest(urlError ?? "Geçersiz URL.");

        try
        {
            var importedCount = await _scraperService.ImportProductsFromLedarabulAsync(
                request.Url,
                request.CategoryId);

            return Ok(new
            {
                Success = true,
                ImportedCount = importedCount,
                Message = $"{importedCount} ürün başarıyla veritabanına eklendi."
            });
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Ürün içe aktarma hatası");
            return StatusCode(500, new
            {
                Success = false,
                Message = "Ürünler içe aktarılırken hata oluştu."
            });
        }
    }
}

public class ImportRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(2048, ErrorMessage = "URL en fazla 2048 karakter olabilir")]
    [System.ComponentModel.DataAnnotations.Url]
    public string Url { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int CategoryId { get; set; } = 1;
}

