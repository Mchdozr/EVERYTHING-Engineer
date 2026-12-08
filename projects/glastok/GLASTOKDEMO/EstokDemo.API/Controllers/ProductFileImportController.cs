using EstokDemo.API.Security;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Imports;
using EstokDemo.Application.Services;
using EstokDemo.Core.Exceptions;
using EstokDemo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/product-import")]
[Authorize(Roles = Roles.Admin)]
public class ProductFileImportController : ControllerBase
{
    private const long MaxBytes = 10 * 1024 * 1024;
    private readonly IProductFileImportService _importService;

    public ProductFileImportController(IProductFileImportService importService)
    {
        _importService = importService;
    }

    [HttpGet("template")]
    public IActionResult Template()
    {
        if (!User.HasPermission(p => p.CanImportData))
            return Forbid();

        var bytes = ProductFileParser.CreateTemplate();
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "urun-ice-aktar.xlsx");
    }

    /// <summary>
    /// İÇE-03: içe aktarmadan önce ön izleme. headerRow: başlık satırı (1'den; 0 = başlık yok; boş = otomatik).
    /// columns: "name:1,price:4" biçiminde alan → sütun (0'dan; -1 = kullanma).
    /// </summary>
    [HttpPost("preview")]
    [RequestSizeLimit(MaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes)]
    public async Task<ActionResult<ProductFilePreviewDto>> Preview(
        IFormFile? file,
        [FromForm] int? headerRow,
        [FromForm] string? columns)
    {
        if (!User.HasPermission(p => p.CanImportData))
            return Forbid();
        if (ValidateFile(file) is { } error)
            return BadRequest(error);

        try
        {
            await using var stream = file!.OpenReadStream();
            return Ok(_importService.Preview(stream, file.FileName, ParseOptions(headerRow, columns)));
        }
        catch (ValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("file")]
    [RequestSizeLimit(MaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes)]
    public async Task<ActionResult<ProductFileImportResultDto>> Import(
        IFormFile? file,
        [FromForm] int categoryId,
        [FromForm] int? headerRow,
        [FromForm] string? columns,
        CancellationToken cancellationToken)
    {
        if (!User.HasPermission(p => p.CanImportData))
            return Forbid();
        if (ValidateFile(file) is { } error)
            return BadRequest(error);
        if (categoryId <= 0)
            return BadRequest("Kategori seçin.");

        try
        {
            await using var stream = file!.OpenReadStream();
            var result = await _importService.ImportAsync(
                stream, file.FileName, categoryId, ParseOptions(headerRow, columns), cancellationToken);
            return Ok(result);
        }
        catch (ValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (NotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    private static string? ValidateFile(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return "Dosya seçin.";
        if (file.Length > MaxBytes)
            return "Dosya en fazla 10 MB olabilir.";
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        return extension is ".xlsx" or ".pdf" ? null : "Yalnızca Excel (.xlsx) veya PDF yüklenebilir.";
    }

    // "name:1,price:4" → { name: 1, price: 4 }; tanınmayan parçalar yok sayılır.
    private static ProductFileParseOptions ParseOptions(int? headerRow, string? columns)
    {
        Dictionary<string, int>? map = null;
        if (!string.IsNullOrWhiteSpace(columns))
        {
            map = new Dictionary<string, int>();
            foreach (var part in columns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pieces = part.Split(':', 2, StringSplitOptions.TrimEntries);
                if (pieces.Length == 2 && ProductFileParser.Fields.Contains(pieces[0])
                    && int.TryParse(pieces[1], out var column) && column is >= -1 and < 100)
                {
                    map[pieces[0]] = column;
                }
            }
        }

        return new ProductFileParseOptions(headerRow, map);
    }
}
