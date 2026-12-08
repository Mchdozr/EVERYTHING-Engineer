namespace EstokDemo.Application.DTOs;

/// <summary>ÜRN-04: işletme ayarları (belge numarası, KDV, para birimi, saat dilimi).</summary>
public class BusinessSettingsDto
{
    public string InvoicePrefix { get; set; } = "FTR";
    public string OrderPrefix { get; set; } = "SIP";
    public bool NumberIncludesYear { get; set; } = true;
    public int NumberDigits { get; set; } = 5;
    public List<decimal> VatRates { get; set; } = [0m, 1m, 10m, 20m];
    public decimal DefaultVatRate { get; set; } = 20m;
    public string CurrencyCode { get; set; } = "TRY";
    public string CurrencySymbol { get; set; } = "₺";
    public int UtcOffsetMinutes { get; set; } = 180;

    // Yalnızca okuma: ekranda önizleme.
    public string? InvoiceNumberExample { get; set; }
    public string? OrderNumberExample { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>FON-18 / ÜRN-04: birim ekleme ve düzenleme.</summary>
public class SaveUnitOfMeasureDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public bool IsActive { get; set; } = true;
}
