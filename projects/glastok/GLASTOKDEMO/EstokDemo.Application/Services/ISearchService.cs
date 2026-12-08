using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

/// <summary>
/// Çağıran kullanıcının her entity tipi için view izinleri.
/// SearchService bu flag'lere göre sonuç döndürür — yetkisiz tipler boş dönsün.
/// </summary>
public record SearchPermissions(bool Products, bool Categories, bool Warehouses)
{
    public static SearchPermissions All { get; } = new(true, true, true);
}

public interface ISearchService
{
    Task<GlobalSearchResponseDto> SearchAsync(string query, int limit, SearchPermissions permissions);
}
