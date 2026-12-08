using EstokDemo.Core.Domain.Specifications;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Specifications;

/// <summary>
/// Specification Evaluator - ISpecification'ı IQueryable'a uygular
/// Bu class specification pattern'deki kriterleri EF Core sorgu zinciri haline getirir
///
/// İşleyiş Sırası:
/// 1. WHERE clause (Criteria)
/// 2. INCLUDE (Eager loading)
/// 3. ORDER BY (Sıralama)
/// 4. PAGING (Skip/Take) - sıralama sonrası gelmelidir
///
/// Kullanım:
/// var query = SpecificationEvaluator&lt;Product&gt;.GetQuery(dbSet, specification);
/// var result = await query.ToListAsync();
/// </summary>
/// <typeparam name="T">Entity tipi</typeparam>
public static class SpecificationEvaluator<T> where T : class
{
    /// <summary>
    /// Specification'ı IQueryable üzerine uygular ve sorgu zinciri döner
    /// </summary>
    /// <param name="inputQuery">Başlangıç query (genellikle DbSet)</param>
    /// <param name="spec">Uygulanacak specification</param>
    /// <returns>Specification uygulanmış IQueryable</returns>
    public static IQueryable<T> GetQuery(IQueryable<T> inputQuery, ISpecification<T> spec)
    {
        var query = inputQuery;

        // ==================== 1. WHERE CLAUSE ====================
        // Filtreleme kriteri varsa WHERE ekle
        // Örnek: p => p.IsActive && p.StockQuantity > 0
        if (spec.Criteria != null)
        {
            query = query.Where(spec.Criteria);
        }

        // ==================== 2. INCLUDES - EAGER LOADING ====================
        // Navigation property'leri yükle (N+1 sorununu önler)

        // Expression based includes: p => p.Category
        query = spec.Includes.Aggregate(query,
            (current, include) => current.Include(include));

        // String based includes: "Category.ParentCategory"
        // İç içe navigation property'ler için
        query = spec.IncludeStrings.Aggregate(query,
            (current, include) => current.Include(include));

        // ==================== 3. ORDER BY - SORTING ====================
        // Sıralama (artan veya azalan)
        // NOT: Hem OrderBy hem OrderByDescending olamaz, son yazılan geçerli olur

        if (spec.OrderBy != null)
        {
            query = query.OrderBy(spec.OrderBy);
        }
        else if (spec.OrderByDescending != null)
        {
            query = query.OrderByDescending(spec.OrderByDescending);
        }

        // ==================== 4. PAGING - SKIP & TAKE ====================
        // Sayfalama - mutlaka sıralama sonrası uygulanmalı
        // Sıralama yoksa EF Core hata verebilir veya tutarsız sonuçlar döner

        if (spec.IsPagingEnabled)
        {
            query = query.Skip(spec.Skip).Take(spec.Take);
        }

        return query;
    }
}
