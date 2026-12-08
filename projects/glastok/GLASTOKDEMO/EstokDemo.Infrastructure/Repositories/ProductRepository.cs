using System.Data;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Repositories;

public class ProductRepository : IProductRepository
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<ProductRepository>? _logger;

    // Maximum records to load for in-memory fallback operations
    private const int MaxFallbackRecords = 1000;

    public ProductRepository(ApplicationDbContext context, ILogger<ProductRepository>? logger = null)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        // Soft-delete contract: hide deactivated products so edit-only callers
        // cannot resurrect them via UpdateProductAsync, and viewers cannot
        // browse "deleted" inventory by direct ID.
        return await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Include(p => p.StockLevels)
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive);
    }

    public async Task<Product?> GetByCodeAsync(string code)
    {
        // Read-only path: AsNoTracking ile change-tracker'a girmesin (ghost-update onleme +
        // bellek baskisini azaltma). Yazma akislari GetByIdAsync uzerinden tracked yukluyor.
        // Code icin EF.Property<string> kullanma — value converter parametrede String→ProductCode cast patlatir.
        var codeVo = ProductCode.Create(code);
        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Include(p => p.StockLevels)
            .Where(p => p.Code == codeVo)
            .FirstOrDefaultAsync();
    }

    public async Task<Product?> GetByBarcodeAsync(string barcode)
    {
        // Read-only path: AsNoTracking — Barcode icin EF.Property<string?> kullanma (converter / InvalidCast).
        var barcodeVo = Barcode.Create(barcode);
        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Include(p => p.StockLevels)
            .Where(p => p.Barcode == barcodeVo)
            .FirstOrDefaultAsync();
    }

    public async Task<IEnumerable<Product>> GetAllAsync()
    {
        // Listeleme ekranlari icin tracked olmaya gerek yok; tracker bloat onleme.
        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Where(p => p.IsActive)
            .ToListAsync();
    }

    public async Task<IEnumerable<Product>> SearchAsync(string searchTerm)
        => await SearchAsync(searchTerm, 20, CancellationToken.None);

    public async Task<IEnumerable<Product>> SearchAsync(
        string searchTerm,
        int take,
        CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 50);
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return await _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Unit)
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        if (!TryGetSearchLikePatterns(searchTerm, out var exact, out var prefix, out var contains))
            return Array.Empty<Product>();
        var ids = await GetActiveProductSearchIdsOrderedAsync(
            exact,
            prefix,
            contains,
            skip: 0,
            take,
            cancellationToken);
        return await LoadProductsByIdsPreserveOrderAsync(ids, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<(IReadOnlyList<Product> Items, int TotalCount)> FindActiveProductsBySearchPagedAsync(
        string searchTerm,
        int pageNumber,
        int pageSize)
    {
        if (!TryGetSearchLikePatterns(searchTerm, out var exact, out var prefix, out var pattern))
        {
            return (Array.Empty<Product>(), 0);
        }

        var totalCount = await GetActiveProductSearchCountAsync(pattern, CancellationToken.None);
        if (totalCount == 0)
        {
            return (Array.Empty<Product>(), 0);
        }

        var skip = (pageNumber - 1) * pageSize;
        var ids = await GetActiveProductSearchIdsOrderedAsync(
            exact,
            prefix,
            pattern,
            skip,
            pageSize,
            CancellationToken.None);
        var items = await LoadProductsByIdsPreserveOrderAsync(ids, CancellationToken.None);
        return (items, totalCount);
    }

    private static bool TryGetSearchLikePatterns(
        string searchTerm,
        out string exact,
        out string prefix,
        out string contains)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            exact = prefix = contains = string.Empty;
            return false;
        }

        var term = searchTerm.Trim();
        term = term[..Math.Min(term.Length, 100)];
        exact = EscapeLikePattern(term);
        prefix = exact + "%";
        contains = "%" + exact + "%";
        return true;
    }

    /// <summary>
    /// Code/Barcode value converter ile LINQ/EF.Property çakışmasın diye LIKE yalnızca ham SQL (parametreli).
    /// </summary>
    private async Task<int> GetActiveProductSearchCountAsync(string pattern, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM [Products] AS [p]
            WHERE [p].[IsActive] = CAST(1 AS bit)
              AND (
                [p].[Name] LIKE @pattern OR [p].[Code] LIKE @pattern
                OR ([p].[Barcode] IS NOT NULL AND [p].[Barcode] LIKE @pattern)
                OR ([p].[Description] IS NOT NULL AND [p].[Description] LIKE @pattern)
              )
            """;

        await _context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var cmd = _context.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = sql;
            AddLikePatternParameter(cmd, pattern);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt32(scalar);
        }
        finally
        {
            await _context.Database.CloseConnectionAsync();
        }
    }

    private async Task<List<int>> GetActiveProductSearchIdsOrderedAsync(
        string exact,
        string prefix,
        string pattern,
        int? skip,
        int? take,
        CancellationToken cancellationToken)
    {
        var sql = """
            SELECT [p].[Id]
            FROM [Products] AS [p]
            WHERE [p].[IsActive] = CAST(1 AS bit)
              AND (
                [p].[Name] LIKE @pattern OR [p].[Code] LIKE @pattern
                OR ([p].[Barcode] IS NOT NULL AND [p].[Barcode] LIKE @pattern)
                OR ([p].[Description] IS NOT NULL AND [p].[Description] LIKE @pattern)
              )
            ORDER BY CASE
                WHEN [p].[Code] = @exact OR [p].[Barcode] = @exact THEN 0
                WHEN [p].[Code] LIKE @prefix OR [p].[Barcode] LIKE @prefix THEN 1
                WHEN [p].[Name] LIKE @prefix THEN 2
                ELSE 3
            END, [p].[Name], [p].[Id]
            """;

        if (skip.HasValue && take.HasValue)
        {
            sql += " OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        }

        await _context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var cmd = _context.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = sql;
            AddLikePatternParameter(cmd, pattern);
            AddStringParameter(cmd, "@exact", exact);
            AddStringParameter(cmd, "@prefix", prefix);
            if (skip.HasValue && take.HasValue)
            {
                var pSkip = cmd.CreateParameter();
                pSkip.ParameterName = "@skip";
                pSkip.DbType = DbType.Int32;
                pSkip.Value = skip.Value;
                cmd.Parameters.Add(pSkip);

                var pTake = cmd.CreateParameter();
                pTake.ParameterName = "@take";
                pTake.DbType = DbType.Int32;
                pTake.Value = take.Value;
                cmd.Parameters.Add(pTake);
            }

            var ids = new List<int>();
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                ids.Add(reader.GetInt32(0));
            }

            return ids;
        }
        finally
        {
            await _context.Database.CloseConnectionAsync();
        }
    }

    private async Task<List<Product>> LoadProductsByIdsPreserveOrderAsync(
        IReadOnlyList<int> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new List<Product>();
        }

        var rows = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);

        var byId = rows.ToDictionary(p => p.Id);
        var ordered = new List<Product>(ids.Count);
        foreach (var id in ids)
        {
            if (byId.TryGetValue(id, out var p))
            {
                ordered.Add(p);
            }
        }

        return ordered;
    }

    private static void AddLikePatternParameter(System.Data.Common.DbCommand cmd, string pattern)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = "@pattern";
        p.Value = pattern;
        cmd.Parameters.Add(p);
    }

    private static void AddStringParameter(
        System.Data.Common.DbCommand cmd,
        string name,
        string value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        cmd.Parameters.Add(parameter);
    }

    private static string EscapeLikePattern(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Replace("[", "[[]", StringComparison.Ordinal)
            .Replace("%", "[%]", StringComparison.Ordinal)
            .Replace("_", "[_]", StringComparison.Ordinal);
    }

    public async Task<Product> AddAsync(Product product)
    {
        await _context.Products.AddAsync(product);
        return product;
    }

    public async Task LockForStockUpdateAsync(IEnumerable<int> productIds, CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsSqlServer() || _context.Database.CurrentTransaction is null)
            return;

        // UPDLOCK transaction bitene kadar tutulur; ikinci işlem burada bekler, sonra güncel satırı okur.
        foreach (var productId in productIds.Distinct().Order())
        {
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM [Products] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {productId}",
                cancellationToken);
        }
    }

    public Task UpdateAsync(Product product)
    {
        // Lost-update fix: tracked entity'lerde Update() cagirmak TUM scalar'lari Modified
        // isaretliyordu (concurrent flow'larin bellekte tutmadigi alanlari da clobber).
        // EF zaten dirty-tracking yapiyor — tracked ise no-op; sadece detached icin Update().
        var entry = _context.Entry(product);
        if (entry.State == EntityState.Detached)
        {
            _context.Products.Update(product);
        }
        product.UpdatedAt = DateTime.UtcNow;
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product != null)
        {
            product.IsActive = false;
            product.UpdatedAt = DateTime.UtcNow;
        }
    }

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.Products.AnyAsync(p => p.Id == id);
    }

    public async Task<bool> CodeExistsAsync(string code, int? excludeId = null)
    {
        // Uniqueness check — EF.Property<string>(Code) yanlis; CLR tipi ProductCode, SQL parametresinde InvalidCast.
        // NOT: Global kontrol (pasif ürünler dahil) — DB'deki Product.Code unique index'i de global
        // (filtered DEĞİL), bu yüzden uygulama-seviyesi kontrol DB ile tutarlı kalır.
        var codeVo = ProductCode.Create(code);
        var query = _context.Products
            .Where(p => p.Code == codeVo);

        if (excludeId.HasValue)
        {
            query = query.Where(p => p.Id != excludeId.Value);
        }

        return await query.AnyAsync();
    }

    public async Task<bool> CodeExistsActiveAsync(string code, int? excludeId = null)
    {
        // Batch 6 fix#8 — yalnızca aktif ürünler arasında çakışma. Servis bunu kullanarak
        // "kod aktif bir üründe mi yoksa pasif (silinmiş) bir üründe mi kullanılıyor" ayrımını
        // yapıp kullanıcıya net mesaj verir.
        var codeVo = ProductCode.Create(code);
        var query = _context.Products
            .Where(p => p.IsActive && p.Code == codeVo);

        if (excludeId.HasValue)
        {
            query = query.Where(p => p.Id != excludeId.Value);
        }

        return await query.AnyAsync();
    }

    public async Task<bool> BarcodeExistsAsync(string barcode, int? excludeId = null)
    {
        // Global kontrol (pasif ürünler dahil) — Barcode unique index'i yalnızca NULL'ları hariç tutar.
        var barcodeVo = Barcode.Create(barcode);
        var query = _context.Products
            .Where(p => p.Barcode == barcodeVo);

        if (excludeId.HasValue)
        {
            query = query.Where(p => p.Id != excludeId.Value);
        }

        return await query.AnyAsync();
    }

    // ==================== SPECIFICATION PATTERN IMPLEMENTATION ====================
    // Specification pattern ile esnek sorgu desteği

    /// <summary>
    /// Specification'a uyan tek ürün döner
    /// </summary>
    public async Task<Product?> FindOneAsync(ISpecification<Product> spec)
    {
        try
        {
            return await ApplySpecification(spec).FirstOrDefaultAsync();
        }
        catch (InvalidOperationException ex) when (IsTranslationFailure(ex))
        {
            // ValueObject kullanımı nedeniyle EF Core translate edemezse
            // Fallback: Limited records to prevent memory issues.
            // GUVENLIK: Sadece query translation hatalarinda fallback'e dus — connection-state /
            // tracking / cancellation hatalari yanlislikla 1000-row'a gecmemeli.
            _logger?.LogWarning(ex, "EF Core translation failed for FindOneAsync, using limited in-memory fallback (max {MaxRecords} records)", MaxFallbackRecords);

            var query = _context.Products.AsQueryable();

            // Include'ları ekle
            if (spec.Includes != null && spec.Includes.Any())
            {
                foreach (var include in spec.Includes)
                {
                    query = query.Include(include);
                }
            }
            else
            {
                query = query.Include(p => p.Category);
                query = query.Include(p => p.Unit);
            }

            // Limit records to prevent memory issues
            var limitedProducts = await query.Take(MaxFallbackRecords).ToListAsync();
            return limitedProducts.FirstOrDefault(spec.Criteria?.Compile() ?? (_ => true));
        }
    }

    /// <summary>
    /// Specification'a uyan tüm ürünleri döner
    /// Kullanım örneği: FindAsync(new LowStockProductsSpecification())
    /// </summary>
    public async Task<IEnumerable<Product>> FindAsync(ISpecification<Product> spec)
    {
        try
        {
            return await ApplySpecification(spec).ToListAsync();
        }
        catch (InvalidOperationException ex) when (IsTranslationFailure(ex))
        {
            // ValueObject kullanımı nedeniyle EF Core translate edemezse
            // Fallback: Limited records to prevent memory issues.
            // GUVENLIK: Sadece query translation hatalarinda fallback'e dus.
            _logger?.LogWarning(ex, "EF Core translation failed for FindAsync, using limited in-memory fallback (max {MaxRecords} records)", MaxFallbackRecords);

            var query = _context.Products.AsQueryable();

            // Include'ları ekle
            if (spec.Includes != null && spec.Includes.Any())
            {
                foreach (var include in spec.Includes)
                {
                    query = query.Include(include);
                }
            }
            else
            {
                query = query.Include(p => p.Category);
                query = query.Include(p => p.Unit);
            }

            // Limit records to prevent memory issues
            var limitedProducts = await query.Take(MaxFallbackRecords).ToListAsync();
            var filtered = limitedProducts.Where(spec.Criteria?.Compile() ?? (_ => true));

            // OrderBy uygula
            if (spec.OrderBy != null)
            {
                filtered = filtered.OrderBy(spec.OrderBy.Compile());
            }
            else if (spec.OrderByDescending != null)
            {
                filtered = filtered.OrderByDescending(spec.OrderByDescending.Compile());
            }

            // Paging uygula
            if (spec.IsPagingEnabled)
            {
                filtered = filtered.Skip(spec.Skip).Take(spec.Take);
            }

            return filtered;
        }
    }

    /// <summary>
    /// Specification'a uyan ürün sayısını döner
    /// Sayfalama için toplam kayıt sayısı hesaplamasında kullanılır
    /// </summary>
    public async Task<int> CountAsync(ISpecification<Product> spec)
    {
        // Pagination dogrulugu icin sessiz fallback yok — translation hatasi varsa
        // istemci yanlis sayfa sayisi gormesin. Hatayi servise birak.
        return await ApplySpecification(spec).CountAsync();
    }

    /// <summary>
    /// Specification'ı IQueryable'a uygular
    /// SpecificationEvaluator ile WHERE, INCLUDE, ORDER BY, PAGING işlemlerini ekler
    /// </summary>
    private IQueryable<Product> ApplySpecification(ISpecification<Product> spec)
    {
        return SpecificationEvaluator<Product>.GetQuery(_context.Products.AsQueryable(), spec);
    }

    /// <summary>
    /// Identifies EF Core LINQ translation failures so we only fall back for those.
    /// Connection-state, tracking, cancellation and other InvalidOperationException
    /// causes are NOT translation failures and must propagate.
    /// </summary>
    private static bool IsTranslationFailure(InvalidOperationException ex)
    {
        var msg = ex.Message ?? string.Empty;
        return msg.Contains("could not be translated", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("translation of", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("translate the LINQ", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("translate this query", StringComparison.OrdinalIgnoreCase)
            || (ex.Source?.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) == true
                && msg.Contains("translat", StringComparison.OrdinalIgnoreCase));
    }
}

