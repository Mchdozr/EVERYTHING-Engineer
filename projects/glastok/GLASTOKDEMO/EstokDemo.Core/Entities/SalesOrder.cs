namespace EstokDemo.Core.Entities;

public enum OrderStatus
{
    Draft = 1,
    Confirmed = 2,
    Invoiced = 3,
    Cancelled = 4
}

public enum FulfillmentStatus
{
    None = 0,
    Preparing = 1,
    Packed = 2,
    Shipped = 3,
    Delivered = 4
}

public class SalesOrder
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public int? WarehouseId { get; set; }
    // init-only — bkz. Invoice.Status. Disardan dogrudan atama state machine bypass.
    private OrderStatus _status = OrderStatus.Draft;
    public OrderStatus Status
    {
        get => _status;
        init => _status = value;
    }
    public decimal SubTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public string? Notes { get; set; }
    public string? DeliveryAddress { get; set; }
    private FulfillmentStatus _fulfillmentStatus = FulfillmentStatus.None;
    public FulfillmentStatus FulfillmentStatus
    {
        get => _fulfillmentStatus;
        init => _fulfillmentStatus = value;
    }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Optimistic concurrency token — Update() pattern'in tum kolonlari Modified isaretledigi
    // gercegi ile birlikte, ayni siparisin eszamanli iki edit'i son-yazan-kazanir lost-update'e
    // dusurmesini onlemek icin RowVersion eklendi. Migration apply edildiginde Configuration
    // tarafinda IsRowVersion() ile aktif olur.
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    // Navigation properties
    public Customer? Customer { get; set; }
    public Warehouse? Warehouse { get; set; }
    public User? CreatedByUser { get; set; }
    public ICollection<SalesOrderItem> Items { get; set; } = new List<SalesOrderItem>();
    // FON-04: bir siparişin birden çok faturası olabilir (iptal edilen + yeniden kesilen); en fazla
    // biri aktiftir (veritabanında filtreli unique index). İptal edilen fatura sipariş bağlantısını korur.
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();

    public void Confirm()
    {
        if (_status != OrderStatus.Draft)
            throw new InvalidOperationException("Sadece taslak siparişler onaylanabilir.");
        if (!Items.Any())
            throw new InvalidOperationException("Boş sipariş onaylanamaz.");
        _status = OrderStatus.Confirmed;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Cancel()
    {
        if (_status == OrderStatus.Invoiced)
            throw new InvalidOperationException("Faturalanmış sipariş iptal edilemez.");
        _status = OrderStatus.Cancelled;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkAsInvoiced()
    {
        if (_status != OrderStatus.Confirmed)
            throw new InvalidOperationException("Sadece onaylanmış siparişler faturalanabilir.");
        _status = OrderStatus.Invoiced;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Faturalanmış bir siparişi tekrar onaylı (Confirmed) duruma döndürür.
    /// Bağlı faturanın iptalinde çağrılır — sipariş tekrar faturalanabilir hale gelir
    /// ve rezervasyon muhasebesi (re-reserve) çağıran tarafından yeniden kurulur.
    /// </summary>
    public void RevertToConfirmed()
    {
        if (_status != OrderStatus.Invoiced)
            throw new InvalidOperationException("Sadece faturalanmış siparişler onaylı duruma döndürülebilir.");
        _status = OrderStatus.Confirmed;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateFulfillmentStatus(FulfillmentStatus newStatus)
    {
        if (_status != OrderStatus.Confirmed && _status != OrderStatus.Invoiced)
            throw new InvalidOperationException("Sadece onaylanmış veya faturalanmış siparişlerin kargo durumu güncellenebilir.");

        var validTransitions = new Dictionary<FulfillmentStatus, FulfillmentStatus[]>
        {
            [FulfillmentStatus.None] = new[] { FulfillmentStatus.Preparing },
            [FulfillmentStatus.Preparing] = new[] { FulfillmentStatus.Packed },
            [FulfillmentStatus.Packed] = new[] { FulfillmentStatus.Shipped },
            [FulfillmentStatus.Shipped] = new[] { FulfillmentStatus.Delivered }
        };

        if (!validTransitions.TryGetValue(_fulfillmentStatus, out var allowed) || !allowed.Contains(newStatus))
            throw new InvalidOperationException($"Geçersiz durum geçişi: {_fulfillmentStatus} → {newStatus}");

        _fulfillmentStatus = newStatus;
        UpdatedAt = DateTime.UtcNow;
    }

    public void RecalculateTotals()
    {
        // Bkz. Invoice.RecalculateTotals: header = sum(rounded line baseAmount) +
        // sum(line VatAmount) - sum(line DiscountAmount). LineTotal toplamlariyla eslesir.
        SubTotal = Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2, MidpointRounding.ToEven));
        DiscountTotal = Items.Sum(i => i.DiscountAmount);
        VatTotal = Items.Sum(i => i.VatAmount);
        GrandTotal = SubTotal - DiscountTotal + VatTotal;
    }
}
