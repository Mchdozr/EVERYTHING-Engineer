using System.Text;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Imports;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Application.Services;

public class ProductFileImportService : IProductFileImportService
{
    private readonly IProductService _productService;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUnitOfMeasureRepository _unitRepository;

    public ProductFileImportService(
        IProductService productService,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        IUnitOfMeasureRepository unitRepository)
    {
        _productService = productService;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _unitRepository = unitRepository;
    }

    public ProductFilePreviewDto Preview(Stream content, string fileName, ProductFileParseOptions? options = null)
    {
        var parsed = ProductFileParser.ParseDetailed(content, fileName, options);
        return new ProductFilePreviewDto
        {
            HeaderRow = parsed.HeaderRow,
            HeaderCells = parsed.HeaderCells.ToList(),
            Columns = parsed.Columns.ToDictionary(pair => pair.Key, pair => pair.Value),
            TotalRows = parsed.Rows.Count,
            ErrorRows = parsed.Rows.Count(row => row.ParseError != null || string.IsNullOrWhiteSpace(row.Name)),
            Rows = parsed.Rows.Take(PreviewRows).ToList()
        };
    }

    private const int PreviewRows = 20;

    public async Task<ProductFileImportResultDto> ImportAsync(
        Stream content,
        string fileName,
        int categoryId,
        ProductFileParseOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!await _categoryRepository.ExistsAsync(categoryId))
            throw new NotFoundException("Kategori", categoryId);

        var categories = await _categoryRepository.GetActiveAsync();
        var categoryIds = categories.ToDictionary(category => Fold(category.Name), category => category.Id);

        // FON-18: birim sütunu kod, ad veya sembolle eşleşir (ADET / Adet / adet, M2 / Metrekare / m²).
        var units = await _unitRepository.GetAllAsync(cancellationToken: cancellationToken);
        var unitIds = new Dictionary<string, int>();
        foreach (var unit in units)
            foreach (var key in new[] { unit.Code, unit.Name, unit.Symbol })
                unitIds.TryAdd(Fold(key), unit.Id);

        var rows = ProductFileParser.ParseDetailed(content, fileName, options).Rows;
        if (rows.Count == 0)
            throw new ValidationException("Dosyada ürün satırı bulunamadı. Ön izlemede başlık satırını ve sütunları kontrol edin.");

        var result = new ProductFileImportResultDto();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var generated = 0;

        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var code = string.IsNullOrWhiteSpace(row.Code)
                ? NextCode(row.Name, ++generated)
                : row.Code.Trim();
            var name = row.Name.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                AddFailure(result, row, code, "Ürün adı boş.");
                continue;
            }

            if (row.ParseError != null)
            {
                AddFailure(result, row, code, row.ParseError);
                continue;
            }

            if (!seen.Add(code))
            {
                AddFailure(result, row, code, "Dosyada aynı ürün kodu tekrar ediyor.");
                continue;
            }

            var barcode = TrimTo(row.Barcode, 50);
            if (barcode != null && !seenBarcodes.Add(barcode))
            {
                AddFailure(result, row, code, "Dosyada aynı barkod tekrar ediyor.");
                continue;
            }

            var resolvedCategory = categoryId;
            if (!string.IsNullOrWhiteSpace(row.CategoryName))
            {
                if (!categoryIds.TryGetValue(Fold(row.CategoryName), out resolvedCategory))
                {
                    AddFailure(result, row, code, $"Kategori bulunamadı: {row.CategoryName}");
                    continue;
                }
            }

            int? unitId = null;
            if (!string.IsNullOrWhiteSpace(row.UnitName))
            {
                if (!unitIds.TryGetValue(Fold(row.UnitName), out var resolvedUnit))
                {
                    AddFailure(result, row, code,
                        $"Birim tanınmadı: {row.UnitName} (geçerli: {string.Join(", ", units.Select(u => u.Symbol))})");
                    continue;
                }
                unitId = resolvedUnit;
            }

            try
            {
                await _productService.CreateProductAsync(new CreateProductDto
                {
                    Code = code.Length > 50 ? code[..50] : code,
                    Name = name.Length > 200 ? name[..200] : name,
                    Description = TrimTo(row.Description, 500),
                    Barcode = barcode,
                    CategoryId = resolvedCategory,
                    // Fiyat kolonu decimal(18,2): kuruşa yuvarla (DB'nin sessiz yuvarlamasına bırakma).
                    UnitPrice = Math.Round(row.UnitPrice, 2, MidpointRounding.AwayFromZero),
                    MinStockLevel = Math.Max(0, row.MinStockLevel),
                    UnitId = unitId
                });
                result.ImportedCount++;
            }
            catch (Exception ex) when (ex is ValidationException or ArgumentException or NotFoundException)
            {
                AddFailure(result, row, code, ex.Message);
            }
            catch (DbUpdateException)
            {
                // İÇE-02: ön kontrolden kaçan tekillik ihlali (eşzamanlı kayıt vb.) tüm içe aktarmayı
                // kesmesin. Başarısız ürün izleyicide kalırsa sonraki her SaveChanges'i de düşürür.
                _unitOfWork.ClearChangeTracker();
                AddFailure(result, row, code, "Ürün kaydedilemedi: kod veya barkod başka bir üründe kullanılıyor olabilir.");
            }
        }

        return result;
    }

    private static void AddFailure(ProductFileImportResultDto result, ProductFileRow row, string code, string error)
    {
        result.FailedCount++;
        if (result.Failures.Count >= 50)
            return;
        result.Failures.Add(new ProductFileImportFailureDto
        {
            RowNumber = row.RowNumber,
            Code = code,
            Name = row.Name,
            Error = error
        });
    }

    private static string NextCode(string name, int sequence)
    {
        var slug = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (slug.Length > 12)
            slug = slug[..12];
        if (slug.Length < 2)
            slug = "URUN";
        return $"IMP-{slug}-{sequence:D3}";
    }

    private static string? TrimTo(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Trim())
        {
            builder.Append(ch switch
            {
                'Ç' or 'ç' => 'c',
                'Ğ' or 'ğ' => 'g',
                'I' or 'İ' or 'ı' or 'i' => 'i',
                'Ö' or 'ö' => 'o',
                'Ş' or 'ş' => 's',
                'Ü' or 'ü' => 'u',
                _ => char.ToLowerInvariant(ch)
            });
        }
        return builder.ToString();
    }
}
