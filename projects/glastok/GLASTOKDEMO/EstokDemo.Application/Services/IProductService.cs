using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

/// <summary>
/// Ürün işlemleri için application service interface
/// </summary>
public interface IProductService
{
    Task<PagedResultDto<ProductDto>> GetProductsAsync(int pageNumber, int pageSize, string? searchTerm);
    Task<ProductDto?> GetProductByIdAsync(int id);
    Task<IEnumerable<ProductDto>> SearchProductsAsync(string searchTerm);
    Task<IEnumerable<ProductDto>> SearchProductsAsync(
        string searchTerm,
        int pageSize,
        CancellationToken cancellationToken);
    Task<ProductDto?> GetProductByBarcodeAsync(string barcode);
    Task<ProductDto> CreateProductAsync(CreateProductDto dto);
    Task UpdateProductAsync(int id, UpdateProductDto dto);
    Task DeleteProductAsync(int id, string? reason = null);
}

