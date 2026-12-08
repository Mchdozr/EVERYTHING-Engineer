using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Exceptions;

namespace EstokDemo.Core.Entities;

public class Product
{
    public int Id { get; set; }

    // Ürün kodu - Value Object kullanımı (validasyon ProductCode içinde)
    public ProductCode Code { get; set; } = ProductCode.Create("TEMP");

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Barkod - Value Object kullanımı (format tespiti Barcode içinde)
    public Barcode? Barcode { get; set; }

    public int CategoryId { get; set; }

    public decimal UnitPriceAmount { get; private set; }

    // Birim fiyat - domain API Money kalır; EF primitive backing field'i map eder.
    public Money UnitPrice
    {
        get => Money.CreateTurkishLira(UnitPriceAmount);
        set => UnitPriceAmount = value.Amount;
    }

    // FON-18: miktarlar ondalıklı (metre, m², kg); izin verilen ondalık sayısı birimden gelir.
    public int UnitId { get; set; } = UnitOfMeasure.DefaultId;
    public UnitOfMeasure? Unit { get; set; }

    /// <summary>Birim sembolü (birim yüklenmemişse "adet").</summary>
    public string UnitSymbol => Unit?.Symbol ?? "adet";

    public decimal StockQuantity { get; set; }

    // Minimum stok seviyesi için backing field ve validasyonlu property
    private decimal _minStockLevel;
    public decimal MinStockLevel
    {
        get => _minStockLevel;
        set
        {
            // Negatif minimum stok kontrolü
            if (value < 0)
                throw new ArgumentException("Minimum stok seviyesi negatif olamaz.", nameof(MinStockLevel));
            _minStockLevel = value;
        }
    }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Optimistic concurrency control
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    // FON-15: katalog alanları (kod, ad, fiyat, kategori...) her düzenlendiğinde artar. Düzenleme
    // formu bunu kullanır; RowVersion her stok hareketinde de değiştiği için form, açıkken yapılan
    // bir satış yüzünden haksız yere reddedilirdi.
    public int CatalogVersion { get; private set; }

    // Navigation properties
    public Category? Category { get; set; }
    public ICollection<StockMovement> StockMovements { get; set; } = new List<StockMovement>();

    // ==================== AGGREGATE ROOT: STOCKLEVEL COLLECTION ====================
    // StockLevel collection - Sadece aggregate root (Product) yönetebilir
    private readonly List<StockLevel> _stockLevels = new();

    /// <summary>
    /// Depo bazlı stok seviyeleri - Sadece okunabilir dış erişim
    /// Değişiklikler sadece ReceiveStock/IssueStock method'ları ile yapılabilir
    /// </summary>
    public IReadOnlyCollection<StockLevel> StockLevels => _stockLevels.AsReadOnly();

    // ==================== DOMAIN EVENTS ====================
    // Domain event'ler - Aggregate root tarafından yayınlanır, UnitOfWork tarafından dispatch edilir
    private readonly List<IDomainEvent> _domainEvents = new();

    /// <summary>
    /// Aggregate tarafından yayınlanan domain event'ler - Sadece okunabilir dış erişim
    /// Event'ler UnitOfWork.SaveChangesAsync() sonrası dispatch edilir
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// Domain event yayınlar (aggregate içinden kullanılır)
    /// </summary>
    /// <param name="domainEvent">Yayınlanacak event</param>
    protected void RaiseDomainEvent(IDomainEvent domainEvent)
    {
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Domain event'leri temizler (UnitOfWork tarafından dispatch sonrası çağrılır)
    /// </summary>
    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }

    // ==================== BUSINESS BEHAVIOR METHODS ====================

    /// <summary>
    /// Ürün bilgilerini iş kurallarına uygun şekilde günceller
    /// </summary>
    /// <param name="code">Yeni ürün kodu (ProductCode value object)</param>
    /// <param name="name">Ürün adı</param>
    /// <param name="description">Ürün açıklaması (opsiyonel)</param>
    /// <param name="barcode">Barkod (opsiyonel)</param>
    /// <param name="categoryId">Kategori ID</param>
    /// <param name="unitPrice">Birim fiyat (Money value object)</param>
    /// <param name="minStockLevel">Minimum stok seviyesi</param>
    public void Update(
        ProductCode code,
        string name,
        string? description,
        Barcode? barcode,
        int categoryId,
        Money unitPrice,
        decimal minStockLevel,
        int? unitId = null)
    {
        // İş kuralı: Aktif olmayan ürünler güncellenemez
        if (!IsActive)
            throw new InvalidOperationException("Pasif ürünler güncellenemez.");

        // İş kuralı: Stoklu ürünün kategorisi değiştirilemez
        if (CategoryId != categoryId && StockQuantity > 0)
            throw new InvalidOperationException(
                "Stokta olan ürünün kategorisi değiştirilemez.");

        // FON-18: stoklu ürünün birimi değişirse miktarlar yeni birimle yorumlanır (10 adet → 10 metre).
        if (unitId.HasValue && unitId.Value != UnitId && StockLevels.Any(level => level.Quantity != 0 || level.ReservedQuantity != 0))
            throw new InvalidOperationException(
                "Stokta veya siparişlere ayrılmış miktarı olan ürünün birimi değiştirilemez.");

        // Değerleri güncelle
        Code = code;
        Name = name;
        Description = description;
        Barcode = barcode;
        CategoryId = categoryId;

        // Fiyat değiştiyse audit/event akışı için ProductPriceChangedEvent fırlat.
        // (AdjustPrice() ile aynı semantik — fark yalnızca reason'ın generic olması.)
        if (UnitPrice != unitPrice)
        {
            var oldPrice = UnitPrice;
            UnitPrice = unitPrice;
            RaiseDomainEvent(new ProductPriceChangedEvent(this, oldPrice, unitPrice, "Ürün güncelleme"));
        }

        MinStockLevel = minStockLevel;
        if (unitId.HasValue && unitId.Value != UnitId)
        {
            UnitId = unitId.Value;
            Unit = null; // yeni birim kaydedildikten sonra yüklenir
        }
        UpdatedAt = DateTime.UtcNow;
        CatalogVersion++;
    }

    /// <summary>
    /// Ürün fiyatını günceller ve nedeni kaydeder
    /// </summary>
    /// <param name="newPrice">Yeni fiyat (Money value object)</param>
    /// <param name="reason">Fiyat değişiklik nedeni</param>
    public void AdjustPrice(Money newPrice, string reason)
    {
        // İş kuralı: Aktif olmayan ürünün fiyatı değiştirilemez
        if (!IsActive)
            throw new InvalidOperationException("Pasif ürünün fiyatı değiştirilemez.");

        // İş kuralı: Fiyat değişiklik nedeni zorunlu
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Fiyat değişiklik nedeni belirtilmelidir.", nameof(reason));

        // Eski fiyatı kaydet (event için)
        var oldPrice = UnitPrice;

        // Fiyatı güncelle
        UnitPrice = newPrice;
        UpdatedAt = DateTime.UtcNow;
        CatalogVersion++;

        // Domain event yayınla - Fiyat değişikliği olayı
        RaiseDomainEvent(new ProductPriceChangedEvent(this, oldPrice, newPrice, reason));
    }

    /// <summary>
    /// Ürünü pasifleştirir (iş kurallarıyla)
    /// </summary>
    /// <param name="reason">Pasifleştirme nedeni</param>
    public void Deactivate(string reason)
    {
        // İş kuralı: Stoklu ürün pasifleştirilemez
        if (StockQuantity > 0)
            throw new InvalidOperationException(
                $"Stokta {Quantities.Format(StockQuantity, UnitSymbol)} bulunduğu için ürün pasifleştirilemez.");

        // İş kuralı: Pasifleştirme nedeni zorunlu
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Pasifleştirme nedeni belirtilmelidir.", nameof(reason));

        IsActive = false;
        UpdatedAt = DateTime.UtcNow;

        // Not: Gelecekte burada ProductDeactivatedEvent yayınlanabilir (Phase 6)
    }

    /// <summary>
    /// Ürünün stok seviyesinin kritik durumda olup olmadığını kontrol eder
    /// </summary>
    /// <returns>Stok kritik seviyedeyse true, değilse false</returns>
    public bool IsStockCritical()
    {
        // Sadece aktif ürünler için kritik stok kontrolü yapılır (tanım: StockThreshold, FON-12)
        return IsActive && StockThreshold.IsLow(StockQuantity, MinStockLevel);
    }

    /// <summary>
    /// Ürünün yeterli stoğa sahip olup olmadığını kontrol eder
    /// </summary>
    /// <param name="required">Gerekli miktar</param>
    /// <returns>Yeterli stok varsa true, yoksa false</returns>
    public bool HasSufficientStock(decimal required)
    {
        // İş kuralı: Pasif ürünlerden stok çıkışı yapılamaz
        if (!IsActive)
            return false;

        return StockQuantity >= required;
    }

    /// <summary>
    /// Toplam stok değerini hesaplar (Birim fiyat × Stok miktarı)
    /// </summary>
    /// <returns>Toplam stok değeri (Money value object)</returns>
    public Money CalculateTotalStockValue()
    {
        // Money value object'in çarpma operatörünü kullan
        return UnitPrice * StockQuantity;
    }

    // ==================== AGGREGATE ROOT: STOCK MANAGEMENT ====================

    /// <summary>
    /// Depoya stok giriş işlemi - Aggregate root method
    /// </summary>
    /// <param name="warehouseId">Depo ID</param>
    /// <param name="quantity">Giriş miktarı</param>
    /// <param name="notes">İşlem notları (opsiyonel)</param>
    public void ReceiveStock(int warehouseId, decimal quantity, string? notes = null)
    {
        // İş kuralı: Pasif ürüne stok girişi yapılamaz
        if (!IsActive)
            throw new InvalidOperationException("Pasif ürüne stok girişi yapılamaz.");

        // İş kuralı: Pozitif miktar kontrolü
        if (quantity <= 0)
            throw new ArgumentException("Stok giriş miktarı pozitif olmalıdır.", nameof(quantity));
        EnsureQuantityPrecision(quantity);

        // StockLevel bul veya oluştur
        var stockLevel = GetStockLevel(warehouseId);
        decimal oldQuantity;

        if (stockLevel == null)
        {
            // Yeni depo için StockLevel oluştur (internal factory kullan)
            stockLevel = StockLevel.Create(Id, warehouseId, 0);
            _stockLevels.Add(stockLevel);
            oldQuantity = 0;
        }
        else
        {
            // Eski miktarı kaydet (event için)
            oldQuantity = stockLevel.Quantity;
        }

        // Stok artır - internal method kullan (invariant korunur)
        stockLevel.IncreaseQuantity(quantity);

        // Toplam stok miktarını yeniden hesapla
        RecalculateTotalStock();

        // Domain event yayınla - Stok seviyesi değişikliği olayı
        RaiseDomainEvent(new StockLevelChangedEvent(
            this,
            warehouseId,
            oldQuantity,
            stockLevel.Quantity,
            MovementType.In,
            notes));
    }

    /// <summary>
    /// Depodan stok çıkış işlemi - Aggregate root method
    /// </summary>
    /// <param name="warehouseId">Depo ID</param>
    /// <param name="quantity">Çıkış miktarı</param>
    /// <param name="notes">İşlem notları (opsiyonel)</param>
    /// <param name="consumeReservation">
    /// true (varsayılan): sipariş→fatura akışı için önce rezerve stok tüketilir, kalan serbest
    /// stoktan düşülür (geriye uyumlu davranış). false: rezervasyona DOKUNULMAZ, yalnızca
    /// AvailableQuantity'den (serbest stok) düşülür ve yetersizse hata fırlatılır — manuel çıkış,
    /// negatif sayım düzeltmesi ve sipariş bağlı OLMAYAN (standalone) faturalar için. Böylece bu
    /// akışlar başka bir siparişin rezerve stoğunu sessizce tüketemez.
    /// </param>
    public void IssueStock(int warehouseId, decimal quantity, string? notes = null, bool consumeReservation = true)
    {
        // İş kuralı: Pasif üründen stok çıkışı yapılamaz
        if (!IsActive)
            throw new InvalidOperationException("Pasif üründen stok çıkışı yapılamaz.");

        // İş kuralı: Pozitif miktar kontrolü
        if (quantity <= 0)
            throw new ArgumentException("Stok çıkış miktarı pozitif olmalıdır.", nameof(quantity));
        EnsureQuantityPrecision(quantity);

        // StockLevel bul
        var stockLevel = GetStockLevel(warehouseId);
        if (stockLevel == null)
            throw new InvalidOperationException("Bu depoda stok kaydı bulunamadı.");

        // Eski miktarı kaydet (event için)
        var oldQuantity = stockLevel.Quantity;

        if (consumeReservation)
        {
            // Rezerve edilmiş stok varsa önce onu tüket (sipariş→fatura akışı için).
            // Tüketim miktarı min(rezerve, talep) — tek seferde rezervasyon kapatılır.
            var fromReservation = Math.Min(stockLevel.ReservedQuantity, quantity);
            var fromFreeStock = quantity - fromReservation;

            if (fromReservation > 0)
                stockLevel.ConsumeReservation(fromReservation);

            if (fromFreeStock > 0)
                stockLevel.DecreaseQuantity(fromFreeStock);
        }
        else
        {
            // Rezervasyona dokunmadan YALNIZCA serbest (kullanılabilir) stoktan düş.
            // AvailableQuantity yetmiyorsa reddet — rezerve edilmiş birimlerin altına inilemez.
            if (stockLevel.AvailableQuantity < quantity)
                throw new InvalidOperationException(
                    $"Yetersiz kullanılabilir stok. Kullanılabilir: {Quantities.Format(stockLevel.AvailableQuantity)}, İstenen: {Quantities.Format(quantity)}");

            stockLevel.DecreaseQuantity(quantity);
        }

        // Toplam stok miktarını yeniden hesapla
        RecalculateTotalStock();

        // Domain event yayınla - Stok seviyesi değişikliği olayı
        RaiseDomainEvent(new StockLevelChangedEvent(
            this,
            warehouseId,
            oldQuantity,
            stockLevel.Quantity,
            MovementType.Out,
            notes));
    }

    /// <summary>
    /// Fiziksel sayım sonucunu kaydeder (FON-14): depodaki miktar sayılan miktara eşitlenir. Sayım
    /// gerçeği yansıttığı için her zaman kaydedilir. Sayılan miktar rezerve miktarın altındaysa
    /// onaylı siparişlerin rezervasyonları korunur (kullanılabilir stok eksiye düşer; yeni satış ve
    /// rezervasyon yapılamaz) ve etkilenen siparişler için <see cref="StockCountShortageEvent"/> yayınlanır.
    /// </summary>
    public void RecordStockCount(int warehouseId, decimal countedQuantity, string? notes = null)
    {
        if (countedQuantity < 0)
            throw new ArgumentException("Sayılan miktar negatif olamaz.", nameof(countedQuantity));
        EnsureQuantityPrecision(countedQuantity);

        var stockLevel = GetStockLevel(warehouseId);
        var currentQuantity = stockLevel?.Quantity ?? 0;
        if (countedQuantity > currentQuantity)
        {
            ReceiveStock(warehouseId, countedQuantity - currentQuantity, notes);
            return;
        }

        if (countedQuantity == currentQuantity)
            return;

        if (!IsActive)
            throw new InvalidOperationException("Pasif üründen stok çıkışı yapılamaz.");

        // Sayılan < mevcut olduğundan stok kaydı vardır. Rezervasyona bakılmaz: sayım fiziksel gerçektir.
        stockLevel!.DecreaseQuantity(currentQuantity - countedQuantity);
        RecalculateTotalStock();

        RaiseDomainEvent(new StockLevelChangedEvent(
            this,
            warehouseId,
            currentQuantity,
            stockLevel.Quantity,
            MovementType.Out,
            notes));

        if (stockLevel.ReservedQuantity > stockLevel.Quantity)
        {
            RaiseDomainEvent(new StockCountShortageEvent(
                this,
                warehouseId,
                stockLevel.Quantity,
                stockLevel.ReservedQuantity));
        }
    }

    /// <summary>
    /// Sipariş onayında belirtilen depodan stok rezerve eder.
    /// Quantity değişmez; AvailableQuantity azalır.
    /// </summary>
    public void ReserveStock(int warehouseId, decimal quantity, string? notes = null)
    {
        if (!IsActive)
            throw new InvalidOperationException("Pasif üründen stok rezerve edilemez.");

        if (quantity <= 0)
            throw new ArgumentException("Rezerve miktar pozitif olmalıdır.", nameof(quantity));
        EnsureQuantityPrecision(quantity);

        var stockLevel = GetStockLevel(warehouseId)
            ?? throw new InvalidOperationException("Bu depoda stok kaydı bulunamadı.");

        var oldAvailable = stockLevel.AvailableQuantity;
        stockLevel.Reserve(quantity);

        // AvailableQuantity dustugunde stok izleme handler'i tetiklensin — Quantity sabit
        // ama efektif olarak musteriye satilabilir stok azaldi.
        RaiseDomainEvent(new StockLevelChangedEvent(
            this,
            warehouseId,
            oldAvailable,
            stockLevel.AvailableQuantity,
            MovementType.Reserve,
            notes));
    }

    /// <summary>
    /// Sipariş iptalinde rezervasyonu serbest bırakır.
    /// </summary>
    public void ReleaseReservation(int warehouseId, decimal quantity, string? notes = null)
    {
        if (quantity <= 0)
            throw new ArgumentException("Serbest bırakılacak miktar pozitif olmalıdır.", nameof(quantity));

        var stockLevel = GetStockLevel(warehouseId)
            ?? throw new InvalidOperationException("Bu depoda stok kaydı bulunamadı.");

        var oldAvailable = stockLevel.AvailableQuantity;
        stockLevel.ReleaseReservation(quantity);

        RaiseDomainEvent(new StockLevelChangedEvent(
            this,
            warehouseId,
            oldAvailable,
            stockLevel.AvailableQuantity,
            MovementType.ReleaseReservation,
            notes));
    }

    /// <summary>
    /// Belirli bir depo için StockLevel kaydını bulur
    /// </summary>
    /// <param name="warehouseId">Depo ID</param>
    /// <returns>StockLevel veya null</returns>
    /// <summary>
    /// FON-18: miktar birimin ondalık hassasiyetine uymalı (adet: tam sayı, metre: 2 ondalık).
    /// Birim yüklenmemişse veritabanı hassasiyeti (3 ondalık) uygulanır.
    /// </summary>
    public void EnsureQuantityPrecision(decimal quantity)
    {
        var decimals = Unit?.DecimalPlaces ?? Quantities.MaxDecimals;
        if (Quantities.HasAtMostDecimals(quantity, decimals))
            return;

        throw new ValidationException(decimals == 0
            ? $"{Name}: miktar tam sayı olmalıdır ({UnitSymbol}). Girilen: {Quantities.Format(quantity)}"
            : $"{Name}: miktar en fazla {decimals} ondalık basamak olabilir ({UnitSymbol}). Girilen: {Quantities.Format(quantity)}");
    }

    private StockLevel? GetStockLevel(int warehouseId)
    {
        return _stockLevels.FirstOrDefault(sl => sl.WarehouseId == warehouseId);
    }

    /// <summary>
    /// Tüm depolardaki stok miktarlarını toplayarak toplam stok miktarını hesaplar
    /// Aggregate consistency sağlar
    /// </summary>
    private void RecalculateTotalStock()
    {
        // Tüm StockLevel'ların toplamı = Toplam stok miktarı
        StockQuantity = _stockLevels.Sum(sl => sl.Quantity);
    }
}

