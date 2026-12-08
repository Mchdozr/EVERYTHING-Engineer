using EstokDemo.Application.DTOs;
using EstokDemo.Application.Imports;

namespace EstokDemo.Application.Services;

public interface IProductFileImportService
{
    Task<ProductFileImportResultDto> ImportAsync(
        Stream content,
        string fileName,
        int categoryId,
        ProductFileParseOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>İÇE-03: veritabanına yazmadan ayrıştırma ön izlemesi.</summary>
    ProductFilePreviewDto Preview(Stream content, string fileName, ProductFileParseOptions? options = null);
}
