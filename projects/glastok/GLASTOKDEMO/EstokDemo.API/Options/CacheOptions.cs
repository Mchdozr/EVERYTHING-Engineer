namespace EstokDemo.API.Options;

/// <summary>
/// Cache yapılandırma seçenekleri
/// </summary>
public class CacheOptions
{
    public const string SectionName = "Cache";

    /// <summary>
    /// Aktif depolar için cache key
    /// </summary>
    public string WarehouseCacheKey { get; set; } = "Warehouses_Active";

    /// <summary>
    /// Aktif kategoriler için cache key
    /// </summary>
    public string CategoryCacheKey { get; set; } = "Categories_Active";

    /// <summary>
    /// Mutlak expiration süresi (dakika)
    /// </summary>
    public int AbsoluteExpirationMinutes { get; set; } = 30;

    /// <summary>
    /// Sliding expiration süresi (dakika)
    /// </summary>
    public int SlidingExpirationMinutes { get; set; } = 10;

    /// <summary>
    /// .NET MemoryCache invariantı: SlidingExpiration < AbsoluteExpiration olmali; aksi
    /// halde girisler her erişimde anında evict edilir. Yanlis config production'a
    /// kaymasin diye startup'ta zorla.
    /// </summary>
    public void Validate()
    {
        if (AbsoluteExpirationMinutes <= 0)
            throw new InvalidOperationException("Cache.AbsoluteExpirationMinutes pozitif olmalı.");
        if (SlidingExpirationMinutes <= 0)
            throw new InvalidOperationException("Cache.SlidingExpirationMinutes pozitif olmalı.");
        if (SlidingExpirationMinutes >= AbsoluteExpirationMinutes)
            throw new InvalidOperationException(
                $"Cache.SlidingExpirationMinutes ({SlidingExpirationMinutes}) Absolute'tan ({AbsoluteExpirationMinutes}) küçük olmalı.");
    }
}

