using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(int id);
    Task<Product?> GetByCodeAsync(string code);
    Task<Product?> GetByBarcodeAsync(string barcode);
    Task<IEnumerable<Product>> GetAllAsync();
    // GetPagedAsync removed - use FindAsync() with ProductsWithPagingSpecification instead
    Task<IEnumerable<Product>> SearchAsync(string searchTerm);
    Task<IEnumerable<Product>> SearchAsync(string searchTerm, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Aktif ürünlerde ad/kod/barkod/açıklama araması (sayfalı). SQL Server ile uyumlu çeviri.
    /// </summary>
    Task<(IReadOnlyList<Product> Items, int TotalCount)> FindActiveProductsBySearchPagedAsync(
        string searchTerm,
        int pageNumber,
        int pageSize);

    Task<Product> AddAsync(Product product);
    Task UpdateAsync(Product product);

    /// <summary>
    /// EŞZ-04: stok değiştirecek işlem, ürün satırlarını transaction sonuna kadar kilitler (artan Id
    /// sırasıyla; deadlock olmasın). Aynı ürüne eşzamanlı işlemler sıraya girer, RowVersion çakışmasıyla
    /// reddedilmez. Ürünler bu çağrıdan SONRA okunmalı. Açık transaction yoksa veya veritabanı
    /// SQL Server değilse hiçbir şey yapmaz.
    /// </summary>
    Task LockForStockUpdateAsync(IEnumerable<int> productIds, CancellationToken cancellationToken = default);
    Task DeleteAsync(int id);
    Task<bool> ExistsAsync(int id);
    Task<bool> CodeExistsAsync(string code, int? excludeId = null);

    /// <summary>
    /// Yalnızca AKTİF ürünler arasında kod çakışması var mı? (Batch 6 fix#8)
    /// CodeExistsAsync global (pasif dahil) kontrol eder — bu metodla servis,
    /// çakışmanın pasif (soft-deleted) bir üründe mi yoksa aktif bir üründe mi
    /// olduğunu ayırt edip kullanıcıya NET mesaj verebilir.
    /// </summary>
    Task<bool> CodeExistsActiveAsync(string code, int? excludeId = null);

    /// <summary>
    /// Barkod başka bir üründe (pasif dahil) kullanılıyor mu? DB'deki filtered unique index
    /// ile tutarlı ön kontrol — çakışma 409 yerine anlaşılır doğrulama hatası olarak dönsün.
    /// </summary>
    Task<bool> BarcodeExistsAsync(string barcode, int? excludeId = null);

    // ==================== SPECIFICATION PATTERN METHODS ====================
    // Specification pattern ile esnek sorgulama - query logic repository'den ayrıştırılır

    /// <summary>
    /// Specification'a uyan TEK kayıt döner
    /// Bulamazsa null döner
    /// </summary>
    Task<Product?> FindOneAsync(ISpecification<Product> spec);

    /// <summary>
    /// Specification'a uyan TÜM kayıtları döner
    /// Kullanım: FindAsync(new LowStockProductsSpecification())
    /// </summary>
    Task<IEnumerable<Product>> FindAsync(ISpecification<Product> spec);

    /// <summary>
    /// Specification'a uyan kayıt sayısını döner
    /// Sayfalama için toplam kayıt sayısını bulmak için kullanılır
    /// </summary>
    Task<int> CountAsync(ISpecification<Product> spec);
}

