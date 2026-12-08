using System.Linq.Expressions;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Specifications;

/// <summary>
/// Product entity için specification'lar
/// Her specification farklı bir sorgu mantığını kapsüller
/// </summary>

// ==================== 1. PRODUCTS WITH CATEGORY ====================

/// <summary>
/// Tüm aktif ürünleri kategorileriyle birlikte getirir
/// Eager loading ile Category navigation property yüklenir
/// Ürün adına göre alfabetik sıralanır
/// </summary>
public class ProductsWithCategorySpecification : BaseSpecification<Product>
{
    public ProductsWithCategorySpecification()
        : base(p => p.IsActive)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.Name);
    }
}

// ==================== 2. LOW STOCK PRODUCTS ====================

/// <summary>
/// Kritik stok seviyesindeki ürünler
/// Minimum stok tanımlı (> 0) ve StockQuantity < MinStockLevel olan aktif ürünler (StockThreshold, FON-12)
/// Stok miktarına göre artan sıralanır (en az stoklu önce)
/// </summary>
public class LowStockProductsSpecification : BaseSpecification<Product>
{
    public LowStockProductsSpecification()
        : base(p => p.IsActive && p.MinStockLevel > 0 && p.StockQuantity < p.MinStockLevel)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.StockQuantity);  // En az stoklu önce
    }
}

// ==================== 3. PRODUCTS BY CATEGORY ====================

/// <summary>
/// Belirli bir kategorideki ürünler
/// CategoryId'ye göre filtreleme yapar
/// Sadece aktif ürünleri getirir
/// </summary>
public class ProductsByCategorySpecification : BaseSpecification<Product>
{
    public ProductsByCategorySpecification(int categoryId)
        : base(p => p.IsActive && p.CategoryId == categoryId)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.Name);
    }
}

// ==================== 4. OUT OF STOCK PRODUCTS ====================

/// <summary>
/// Stokta olmayan (tükenmiş) ürünler
/// StockQuantity = 0 olan aktif ürünler
/// Ürün adına göre alfabetik sıralanır
/// </summary>
public class OutOfStockProductsSpecification : BaseSpecification<Product>
{
    public OutOfStockProductsSpecification()
        : base(p => p.IsActive && p.StockQuantity == 0)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.Name);
    }
}

// ==================== 5. PRODUCTS WITH SUFFICIENT STOCK ====================

/// <summary>
/// Yeterli stoku olan ürünler
/// Minimum gerekli miktardan fazla stoku olan aktif ürünler
/// Stok kontrolü için kullanılır (sipariş işleme vb.)
/// </summary>
public class ProductsWithSufficientStockSpecification : BaseSpecification<Product>
{
    public ProductsWithSufficientStockSpecification(int requiredQuantity)
        : base(p => p.IsActive && p.StockQuantity >= requiredQuantity)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.Name);
    }
}

// ==================== 6. PRODUCTS WITH PAGING ====================

/// <summary>
/// Sayfalanmış ürün listesi
/// Aktif ürünleri sayfalama ile getirir
/// Ürün adına göre alfabetik sıralanır
/// </summary>
public class ProductsWithPagingSpecification : BaseSpecification<Product>
{
    public ProductsWithPagingSpecification(int pageNumber, int pageSize)
        : base(p => p.IsActive)
    {
        AddInclude(p => p.Category);
        ApplyOrderBy(p => p.Name);
        ApplyPagingWithPageNumber(pageNumber, pageSize);
    }
}

// ==================== 7. PRODUCT BY CODE ====================

/// <summary>
/// Ürün koduna göre tek ürün getirme
/// Aktif/pasif ayırt etmez (kod unique olduğu için)
/// </summary>
public class ProductByCodeSpecification : BaseSpecification<Product>
{
    public ProductByCodeSpecification(string code)
        : base(BuildEqualsCode(code))
    {
        AddInclude(p => p.Category);
    }

    private static Expression<Func<Product, bool>> BuildEqualsCode(string code)
    {
        var vo = ProductCode.Create(code);
        return p => p.Code == vo;
    }
}
