namespace EstokDemo.Core.Entities;

/// <summary>
/// Depo bazlı stok seviyesi - Product aggregate'inin child entity'si
/// Sadece Product aggregate root üzerinden oluşturulabilir ve değiştirilebilir
/// </summary>
public class StockLevel
{
    // Private constructor - Sadece aggregate (Product) oluşturabilir
    private StockLevel()
    {
    }

    public int Id { get; set; }
    public int ProductId { get; set; }
    public int WarehouseId { get; set; }

    // Stok miktarı için backing field ve validasyonlu property
    private decimal _quantity;
    public decimal Quantity
    {
        get => _quantity;
        private set  // Sadece entity içinden değiştirilebilir
        {
            // Negatif stok kontrolü
            if (value < 0)
                throw new InvalidOperationException("Stok miktarı negatif olamaz.");
            _quantity = value;
        }
    }

    // Sipariş onayı sırasında ayrılmış (rezerve edilmiş) miktar.
    // Quantity içindedir; AvailableQuantity = Quantity - ReservedQuantity.
    private decimal _reservedQuantity;
    public decimal ReservedQuantity
    {
        get => _reservedQuantity;
        private set
        {
            if (value < 0)
                throw new InvalidOperationException("Rezerve miktar negatif olamaz.");
            _reservedQuantity = value;
        }
    }

    public decimal AvailableQuantity => Quantity - ReservedQuantity;

    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;

    // Optimistic concurrency control
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    // Navigation properties
    public Product? Product { get; set; }
    public Warehouse? Warehouse { get; set; }

    // ==================== INTERNAL FACTORY & METHODS ====================
    // Bu method'lar sadece Core assembly içinden (Product aggregate) erişilebilir

    /// <summary>
    /// StockLevel oluşturma factory method
    /// </summary>
    /// <param name="productId">Ürün ID</param>
    /// <param name="warehouseId">Depo ID</param>
    /// <param name="initialQuantity">Başlangıç stok miktarı</param>
    /// <returns>Yeni StockLevel instance</returns>
    public static StockLevel Create(int productId, int warehouseId, decimal initialQuantity)
    {
        // Negatif başlangıç kontrolü
        if (initialQuantity < 0)
            throw new ArgumentException("Başlangıç stok miktarı negatif olamaz.", nameof(initialQuantity));

        return new StockLevel
        {
            ProductId = productId,
            WarehouseId = warehouseId,
            _quantity = initialQuantity,
            LastUpdated = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Stok artırma method'u - Internal, sadece Product aggregate kullanabilir
    /// </summary>
    /// <param name="amount">Artış miktarı</param>
    internal void IncreaseQuantity(decimal amount)
    {
        // Pozitif artış kontrolü
        if (amount <= 0)
            throw new ArgumentException("Artış miktarı pozitif olmalıdır.", nameof(amount));

        Quantity += amount;
        LastUpdated = DateTime.UtcNow;
    }

    /// <summary>
    /// Stok azaltma method'u - Internal, sadece Product aggregate kullanabilir
    /// Yeterli stok kontrolü ile
    /// </summary>
    /// <param name="amount">Azaltma miktarı</param>
    internal void DecreaseQuantity(decimal amount)
    {
        // Pozitif azaltma kontrolü
        if (amount <= 0)
            throw new ArgumentException("Azaltma miktarı pozitif olmalıdır.", nameof(amount));

        // Yeterli stok kontrolü
        if (Quantity < amount)
            throw new InvalidOperationException(
                $"Yetersiz stok. Mevcut: {Quantities.Format(Quantity)}, İstenen: {Quantities.Format(amount)}");

        Quantity -= amount;
        LastUpdated = DateTime.UtcNow;
    }

    /// <summary>
    /// Stok miktarını doğrudan set eder - Repository için gerekli
    /// </summary>
    /// <param name="quantity">Yeni stok miktarı</param>
    public void SetQuantity(decimal quantity)
    {
        if (quantity < 0)
            throw new ArgumentException("Stok miktarı negatif olamaz.", nameof(quantity));

        _quantity = quantity;
        LastUpdated = DateTime.UtcNow;
    }

    /// <summary>
    /// Sipariş onayında stok rezerve eder. Quantity değişmez, ReservedQuantity artar.
    /// </summary>
    internal void Reserve(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Rezerve miktar pozitif olmalıdır.", nameof(amount));

        if (AvailableQuantity < amount)
            throw new InvalidOperationException(
                $"Yetersiz kullanılabilir stok. Kullanılabilir: {Quantities.Format(AvailableQuantity)}, İstenen: {Quantities.Format(amount)}");

        ReservedQuantity += amount;
        LastUpdated = DateTime.UtcNow;
    }

    /// <summary>
    /// Sipariş iptalinde rezervasyonu serbest bırakır. Quantity değişmez.
    /// </summary>
    internal void ReleaseReservation(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Serbest bırakılacak miktar pozitif olmalıdır.", nameof(amount));

        if (ReservedQuantity < amount)
            throw new InvalidOperationException(
                $"Rezerve miktar yetersiz. Rezerve: {Quantities.Format(ReservedQuantity)}, Talep: {Quantities.Format(amount)}");

        ReservedQuantity -= amount;
        LastUpdated = DateTime.UtcNow;
    }

    /// <summary>
    /// Fatura kesilirken rezerve stoğu tüketir. Hem Quantity hem ReservedQuantity birlikte düşer.
    /// </summary>
    internal void ConsumeReservation(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Tüketilecek miktar pozitif olmalıdır.", nameof(amount));

        if (ReservedQuantity < amount)
            throw new InvalidOperationException(
                $"Rezerve miktar yetersiz. Rezerve: {Quantities.Format(ReservedQuantity)}, Talep: {Quantities.Format(amount)}");

        if (Quantity < amount)
            throw new InvalidOperationException(
                $"Toplam stok yetersiz. Mevcut: {Quantities.Format(Quantity)}, Talep: {Quantities.Format(amount)}");

        ReservedQuantity -= amount;
        Quantity -= amount;
        LastUpdated = DateTime.UtcNow;
    }
}


