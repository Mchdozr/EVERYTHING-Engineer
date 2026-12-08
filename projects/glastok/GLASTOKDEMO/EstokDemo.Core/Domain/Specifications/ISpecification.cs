using System.Linq.Expressions;

namespace EstokDemo.Core.Domain.Specifications;

/// <summary>
/// Specification Pattern - Query logic'i kapsülleyen temel interface
/// Repository'lerdeki karmaşık sorgu mantığını ayrıştırır ve yeniden kullanılabilir hale getirir
///
/// Specification Pattern Faydaları:
/// - Query logic'i repository'den ayrışır
/// - Birleştirilebilir (composable): AND, OR, NOT ile kombinasyon
/// - Test edilebilir: Veritabanı olmadan unit test
/// - Yeniden kullanılabilir: Aynı spec birden fazla yerde kullanılır
/// </summary>
/// <typeparam name="T">Entity tipi (Product, StockMovement, vb.)</typeparam>
public interface ISpecification<T>
{
    /// <summary>
    /// WHERE clause - Filtreleme kriteri
    /// Örnek: p => p.IsActive && p.StockQuantity > 0
    /// </summary>
    Expression<Func<T, bool>>? Criteria { get; }

    /// <summary>
    /// INCLUDE expressions - Navigation property'leri eager load etmek için
    /// Örnek: p => p.Category, p => p.StockLevels
    /// EF Core Include() method'u ile kullanılır
    /// </summary>
    List<Expression<Func<T, object?>>> Includes { get; }

    /// <summary>
    /// INCLUDE strings - İç içe navigation property'ler için string path
    /// Örnek: "Category.ParentCategory", "StockLevels.Warehouse"
    /// Karmaşık ilişkiler için expression yerine string kullanımı
    /// </summary>
    List<string> IncludeStrings { get; }

    /// <summary>
    /// ORDER BY - Artan sıralama
    /// Örnek: p => p.Name, p => p.CreatedAt
    /// </summary>
    Expression<Func<T, object?>>? OrderBy { get; }

    /// <summary>
    /// ORDER BY DESC - Azalan sıralama
    /// Örnek: p => p.Date (en yeni önce)
    /// </summary>
    Expression<Func<T, object?>>? OrderByDescending { get; }

    /// <summary>
    /// PAGING - Kaç kayıt atlanacak (SKIP)
    /// Sayfa numarasına göre hesaplanır: (pageNumber - 1) * pageSize
    /// </summary>
    int Skip { get; }

    /// <summary>
    /// PAGING - Kaç kayıt alınacak (TAKE)
    /// Sayfa başına kayıt sayısı (page size)
    /// </summary>
    int Take { get; }

    /// <summary>
    /// Paging aktif mi?
    /// false ise Skip/Take uygulanmaz (tüm sonuçlar gelir)
    /// </summary>
    bool IsPagingEnabled { get; }
}
