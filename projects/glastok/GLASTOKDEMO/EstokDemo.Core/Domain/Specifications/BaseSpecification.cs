using System.Linq.Expressions;

namespace EstokDemo.Core.Domain.Specifications;

/// <summary>
/// Specification Pattern - Base implementation
/// Concrete specification class'ları bu base class'tan türetilir
/// Fluent API ile WHERE, INCLUDE, ORDER BY, PAGING işlemlerini kolaylaştırır
///
/// Kullanım Örneği:
/// public class LowStockProductsSpec : BaseSpecification&lt;Product&gt;
/// {
///     public LowStockProductsSpec()
///         : base(p => p.IsActive && p.StockQuantity &lt;= p.MinStockLevel)
///     {
///         AddInclude(p => p.Category);
///         ApplyOrderBy(p => p.StockQuantity);
///     }
/// }
/// </summary>
/// <typeparam name="T">Entity tipi</typeparam>
public abstract class BaseSpecification<T> : ISpecification<T>
{
    /// <summary>
    /// Constructor - WHERE clause (criteria) ile specification oluşturur
    /// </summary>
    /// <param name="criteria">Filtreleme expression'ı (opsiyonel)</param>
    protected BaseSpecification(Expression<Func<T, bool>>? criteria = null)
    {
        Criteria = criteria;
    }

    // ==================== ISpecification IMPLEMENTATION ====================

    public Expression<Func<T, bool>>? Criteria { get; }

    public List<Expression<Func<T, object?>>> Includes { get; } = new();

    public List<string> IncludeStrings { get; } = new();

    public Expression<Func<T, object?>>? OrderBy { get; private set; }

    public Expression<Func<T, object?>>? OrderByDescending { get; private set; }

    public int Skip { get; private set; }

    public int Take { get; private set; }

    public bool IsPagingEnabled { get; private set; } = false;

    // ==================== FLUENT API METHODS ====================

    /// <summary>
    /// Navigation property eager load ekler (INCLUDE)
    /// Kullanım: AddInclude(p => p.Category)
    /// </summary>
    protected void AddInclude(Expression<Func<T, object?>> includeExpression)
    {
        Includes.Add(includeExpression);
    }

    /// <summary>
    /// String path ile include ekler (iç içe navigation property'ler için)
    /// Kullanım: AddInclude("Category.ParentCategory")
    /// </summary>
    protected void AddInclude(string includeString)
    {
        IncludeStrings.Add(includeString);
    }

    /// <summary>
    /// Artan sıralama ekler (ORDER BY)
    /// Kullanım: ApplyOrderBy(p => p.Name)
    /// </summary>
    protected void ApplyOrderBy(Expression<Func<T, object?>> orderByExpression)
    {
        OrderBy = orderByExpression;
    }

    /// <summary>
    /// Azalan sıralama ekler (ORDER BY DESC)
    /// Kullanım: ApplyOrderByDescending(p => p.CreatedAt)
    /// </summary>
    protected void ApplyOrderByDescending(Expression<Func<T, object?>> orderByDescExpression)
    {
        OrderByDescending = orderByDescExpression;
    }

    /// <summary>
    /// Sayfalama ekler (SKIP ve TAKE)
    /// </summary>
    /// <param name="skip">Atlanacak kayıt sayısı</param>
    /// <param name="take">Alınacak kayıt sayısı</param>
    protected void ApplyPaging(int skip, int take)
    {
        Skip = skip;
        Take = take;
        IsPagingEnabled = true;
    }

    /// <summary>
    /// Sayfa numarası ve sayfa boyutu ile sayfalama ekler
    /// </summary>
    /// <param name="pageNumber">Sayfa numarası (1'den başlar)</param>
    /// <param name="pageSize">Sayfa başına kayıt sayısı</param>
    protected void ApplyPagingWithPageNumber(int pageNumber, int pageSize)
    {
        Skip = (pageNumber - 1) * pageSize;
        Take = pageSize;
        IsPagingEnabled = true;
    }
}
