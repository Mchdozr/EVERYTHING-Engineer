namespace EstokDemo.Core.Entities;

/// <summary>
/// Stok hareket tipleri
/// </summary>
public enum MovementType
{
    In = 1,         // Giriş - depoya mal kabul
    Out = 2,        // Çıkış - depodan mal çıkışı
    Transfer = 3,   // Transfer - depolar arası transfer
    Adjustment = 4, // Düzeltme - sayım sonrası stok düzeltme
    Return = 5,     // İade - müşteri iadesi veya satın alma iadesi
    Sale = 6,       // Satış - fatura kesildiğinde otomatik stok çıkışı
    Reserve = 7,    // Rezervasyon - sipariş onaylandiginda available stok dustur
    ReleaseReservation = 8 // Rezervasyon iptali - sipariş iptal edildiginde geri alir
}

/// <summary>
/// Stok hareketi entity'si
/// Tüm stok giriş/çıkış/transfer/düzeltme/iade işlemlerini kayıt altına alır
/// </summary>
public class StockMovement
{
    public int Id { get; set; }
    public int ProductId { get; set; }

    /// <summary>
    /// Kaynak depo ID'si
    /// - In: hedef depo (mal giren depo)
    /// - Out: kaynak depo (mal çıkan depo)
    /// - Transfer: kaynak depo (mal çıkan depo)
    /// - Adjustment: düzeltme yapılan depo
    /// - Return: iade alınan depo
    /// </summary>
    public int WarehouseId { get; set; }

    /// <summary>
    /// Hedef depo ID'si (sadece Transfer işlemlerinde kullanılır)
    /// Transfer işleminde kaynak depodan hedef depoya mal transferi yapılır
    /// Diğer işlem tiplerinde null olmalıdır
    /// </summary>
    public int? DestinationWarehouseId { get; set; }

    public MovementType MovementType { get; set; }
    public decimal Quantity { get; set; }
    public decimal? QuantityDelta { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public int? UserId { get; set; }
    public string? CreatedByUsername { get; set; }
    public string? IpAddress { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public Product? Product { get; set; }
    public Warehouse? Warehouse { get; set; }
    public Warehouse? DestinationWarehouse { get; set; }
    public User? User { get; set; }

    /// <summary>
    /// Stok hareketi iş kurallarını doğrular
    /// </summary>
    public void Validate()
    {
        // Miktar kontrolü
        if (Quantity <= 0)
            throw new InvalidOperationException("Stok hareket miktarı pozitif olmalıdır.");

        if (MovementType == MovementType.Adjustment)
        {
            if (QuantityDelta is 0)
                throw new InvalidOperationException("Düzeltme farkı sıfır olamaz.");
            if (QuantityDelta.HasValue && Math.Abs(QuantityDelta.Value) != Quantity)
                throw new InvalidOperationException("Düzeltme farkının mutlak değeri miktarla eşleşmelidir.");
        }
        else if (QuantityDelta.HasValue)
        {
            throw new InvalidOperationException("Düzeltme farkı yalnızca Adjustment hareketinde kullanılabilir.");
        }

        // MovementType'a göre validasyon
        switch (MovementType)
        {
            case MovementType.In:
            case MovementType.Out:
                // Giriş ve Çıkış işlemlerinde hedef depo olmamalı
                if (DestinationWarehouseId.HasValue)
                    throw new InvalidOperationException(
                        $"{MovementType} işleminde hedef depo belirtilemez.");
                break;

            case MovementType.Transfer:
                // Transfer işleminde hedef depo zorunlu
                if (!DestinationWarehouseId.HasValue)
                    throw new InvalidOperationException(
                        "Transfer işleminde hedef depo belirtilmelidir.");

                // Kaynak ve hedef depo aynı olamaz
                if (WarehouseId == DestinationWarehouseId.Value)
                    throw new InvalidOperationException(
                        "Transfer işleminde kaynak ve hedef depo aynı olamaz.");
                break;

            case MovementType.Adjustment:
            case MovementType.Return:
            case MovementType.Sale:
                if (DestinationWarehouseId.HasValue)
                    throw new InvalidOperationException(
                        $"{MovementType} işleminde hedef depo belirtilemez.");
                break;

            default:
                throw new InvalidOperationException(
                    $"Geçersiz hareket tipi: {MovementType}");
        }
    }
}

