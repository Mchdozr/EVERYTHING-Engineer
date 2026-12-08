using EstokDemo.Core.Enums;

namespace EstokDemo.Core.Entities;

public enum InvoiceType
{
    Sales = 1,
    Return = 2
}

public enum InvoiceStatus
{
    Draft = 1,
    Issued = 2,
    Cancelled = 3
}

public class Invoice
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public InvoiceType Type { get; set; } = InvoiceType.Sales;
    public int CustomerId { get; set; }
    public int? SalesOrderId { get; set; }
    public int? WarehouseId { get; set; }
    // Status object initializer'da bir defaya mahsus set edilebilir (init); sonra
    // Issue/Cancel metotlari uzerinden ozel olarak yazilir. Disardan dogrudan atama
    // state machine'i bypass ediyordu — init + private set kombinasyonu derleme
    // zamani hatasina cevirir.
    private InvoiceStatus _status = InvoiceStatus.Draft;
    public InvoiceStatus Status
    {
        get => _status;
        init => _status = value;
    }
    public DateTime IssueDate { get; set; } = DateTime.UtcNow;
    public DateTime? DueDate { get; set; }
    public decimal SubTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public string? Notes { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // FON-13: kesim anındaki satıcı (firma profili) ve alıcı (müşteri) kimliği, JSON. Profil veya müşteri
    // kaydı sonradan değişse de kesilmiş faturanın PDF'i değişmez. Taslakta boştur; kesimden önceki
    // faturalarda boşsa PDF güncel kayıttan basılır.
    public string? SellerSnapshotJson { get; set; }
    public string? BuyerSnapshotJson { get; set; }

    // e-Fatura hazırlık alanları (legacy — korunuyor)
    public string? EInvoiceId { get; set; }
    public string? EInvoiceStatus { get; set; }

    // e-Fatura entegrasyon alanları
    public Guid? EInvoiceUuid { get; set; }
    public EInvoiceScenario? EInvoiceScenario { get; set; }
    public EInvoiceDocumentStatus EInvoiceDocumentStatus { get; set; } = EInvoiceDocumentStatus.None;
    public DateTime? EInvoiceSentAt { get; set; }
    public DateTime? EInvoiceAcceptedAt { get; set; }

    // Navigation properties
    public Customer? Customer { get; set; }
    public SalesOrder? SalesOrder { get; set; }
    public Warehouse? Warehouse { get; set; }
    public User? CreatedByUser { get; set; }
    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();

    public void Issue()
    {
        if (_status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Sadece taslak faturalar kesilebilir.");
        if (!Items.Any())
            throw new InvalidOperationException("Boş fatura kesilemez.");
        _status = InvoiceStatus.Issued;
        IssueDate = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Cancel()
    {
        if (_status != InvoiceStatus.Issued)
            throw new InvalidOperationException("Sadece kesilmiş faturalar iptal edilebilir.");
        _status = InvoiceStatus.Cancelled;
        UpdatedAt = DateTime.UtcNow;
    }

    public void RecalculateTotals()
    {
        // Header toplamlari, line-level rounding'i koruyacak sekilde her satirin
        // YUVARLANMIS baseAmount'undan toplanir. Aksi halde GrandTotal != Items.Sum(LineTotal)
        // olur ve e-fatura validasyonu (XML satir toplami = header toplami) reddeder.
        SubTotal = Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2, MidpointRounding.ToEven));
        DiscountTotal = Items.Sum(i => i.DiscountAmount);
        VatTotal = Items.Sum(i => i.VatAmount);
        GrandTotal = SubTotal - DiscountTotal + VatTotal;
    }
}
