using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Services;

public class SearchService : ISearchService
{
    private readonly ApplicationDbContext _context;
    private readonly IProductRepository _productRepository;

    public SearchService(ApplicationDbContext context, IProductRepository productRepository)
    {
        _context = context;
        _productRepository = productRepository;
    }

    public async Task<GlobalSearchResponseDto> SearchAsync(string query, int limit, SearchPermissions permissions)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
            return new GlobalSearchResponseDto();

        // Use LIKE pattern for SQL Server (case-insensitive by default with default collation).
        // SQL LIKE meta-karakterleri escape ediliyor — kullanici "%" / "_" gondererek tum
        // tabloyu match ettirip yapay full-table-scan tetikleyemesin.
        var escaped = query.Trim()
            .Replace("[", "[[]")
            .Replace("%", "[%]")
            .Replace("_", "[_]");
        var searchPattern = $"%{escaped}%";

        var response = new GlobalSearchResponseDto();

        // Sequential — DbContext thread-safe değildir; aynı context üzerinde
        // Task.WhenAll ile paralel sorgu "A second operation was started on this
        // context before a previous operation completed" hatası fırlatır.
        // Limit küçük (max 50) olduğu için 3 sequential sorgu pratikte hızlıdır.
        // Permission filter: kullanıcının view yetkisi olmayan entity tipi için
        // sorgu hiç çalıştırılmıyor — global search permission'ı tek başına
        // entity bazlı yetkileri bypass etmemeli.
        if (permissions.Products)
            response.Products = await SearchProductsAsync(query.Trim(), limit);
        if (permissions.Categories)
            response.Categories = await SearchCategoriesAsync(searchPattern, limit);
        if (permissions.Warehouses)
            response.Warehouses = await SearchWarehousesAsync(searchPattern, limit);

        response.TotalCount = response.Products.Count + response.Categories.Count + response.Warehouses.Count;

        return response;
    }

    private async Task<List<SearchResultDto>> SearchProductsAsync(string term, int limit)
    {
        // FON-01: Code/Barcode value object'lerinin .Value erişimi LINQ'te SQL'e çevrilemiyordu → her
        // aramada 500. Ürün listesinin parametreli ham SQL araması kullanılır (LIKE kaçışı repository'de;
        // kod/barkod tam eşleşmesi önce sıralanır).
        var products = await _productRepository.SearchAsync(term, limit, CancellationToken.None);
        return products
            .Select(p => new SearchResultDto
            {
                Id = p.Id,
                EntityType = "Product",
                Title = p.Name,
                Subtitle = p.Code.Value,
                Description = p.Category?.Name,
                NavigationUrl = "/products"
            })
            .ToList();
    }

    private async Task<List<SearchResultDto>> SearchCategoriesAsync(string searchPattern, int limit)
    {
        return await _context.Categories
            .Where(c => c.IsActive &&
                (EF.Functions.Like(c.Name, searchPattern) ||
                 (c.Description != null && EF.Functions.Like(c.Description, searchPattern))))
            .OrderBy(c => c.Name)
            .Take(limit)
            .Select(c => new SearchResultDto
            {
                Id = c.Id,
                EntityType = "Category",
                Title = c.Name,
                Subtitle = c.Description,
                NavigationUrl = "/categories"
            })
            .ToListAsync();
    }

    private async Task<List<SearchResultDto>> SearchWarehousesAsync(string searchPattern, int limit)
    {
        return await _context.Warehouses
            .Where(w => w.IsActive &&
                (EF.Functions.Like(w.Name, searchPattern) ||
                 EF.Functions.Like(w.Code, searchPattern) ||
                 (w.Address != null && EF.Functions.Like(w.Address, searchPattern))))
            .OrderBy(w => w.Name)
            .Take(limit)
            .Select(w => new SearchResultDto
            {
                Id = w.Id,
                EntityType = "Warehouse",
                Title = w.Name,
                Subtitle = w.Code,
                Description = w.Address,
                NavigationUrl = "/warehouses"
            })
            .ToListAsync();
    }
}
