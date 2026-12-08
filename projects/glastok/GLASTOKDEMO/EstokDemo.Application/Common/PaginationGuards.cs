namespace EstokDemo.Application.Common;

/// <summary>
/// Sayfalama parametrelerini güvenli sınırlara çeker. Service katmanında
/// (controller değil) uygulanır — böylece ApiService veya başka çağıranlar
/// üst sınır bypass edemez.
/// </summary>
public static class PaginationGuards
{
    public const int MaxPageSize = 200;
    public const int DefaultPageSize = 10;

    public static (int PageNumber, int PageSize) Clamp(int pageNumber, int pageSize)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = DefaultPageSize;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;
        return (pageNumber, pageSize);
    }
}
