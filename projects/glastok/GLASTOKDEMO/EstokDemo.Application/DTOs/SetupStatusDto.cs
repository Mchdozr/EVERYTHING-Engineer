namespace EstokDemo.Application.DTOs;

/// <summary>ÜRN-05: ilk kurulum sihirbazı adımlarının durumu (veritabanından hesaplanır).</summary>
public class SetupStatusDto
{
    public bool CompanyProfileComplete { get; set; }
    public int WarehouseCount { get; set; }
    public int CategoryCount { get; set; }
    public int ProductCount { get; set; }
    public bool HasOpeningStock { get; set; }
    public int UserCount { get; set; }
    public int CustomerCount { get; set; }
    public string? LastOrderNumber { get; set; }
    public string? LastInvoiceNumber { get; set; }

    /// <summary>Zorunlu adımlar: firma, depo, kategori, ürün, açılış stoğu.</summary>
    public int RequiredCompleted =>
        (CompanyProfileComplete ? 1 : 0) + (WarehouseCount > 0 ? 1 : 0) + (CategoryCount > 0 ? 1 : 0)
        + (ProductCount > 0 ? 1 : 0) + (HasOpeningStock ? 1 : 0);

    public const int RequiredTotal = 5;

    public bool IsComplete => RequiredCompleted == RequiredTotal;
}
