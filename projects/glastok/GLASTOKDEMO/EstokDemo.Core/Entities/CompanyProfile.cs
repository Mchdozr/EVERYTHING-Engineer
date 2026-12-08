namespace EstokDemo.Core.Entities;

public class CompanyProfile
{
    public int Id { get; set; }
    public string TaxNumber { get; set; } = string.Empty;
    public string CompanyTitle { get; set; } = string.Empty;
    public string TaxOffice { get; set; } = string.Empty;

    public string? StreetName { get; set; }
    public string? BuildingNumber { get; set; }
    public string? CitySubdivision { get; set; }
    public string City { get; set; } = string.Empty;
    public string? PostalZone { get; set; }
    public string Country { get; set; } = "Türkiye";

    public string EInvoiceIntegrator { get; set; } = "Mock";
    public string? SenderAlias { get; set; }

    public string? EncryptedUsername { get; set; }
    public string? EncryptedPassword { get; set; }
    public string? EncryptedApiKey { get; set; }
    public string? GatewayBaseUrl { get; set; }
    public bool IsProduction { get; set; }

    public string InvoiceSeriesPrefix { get; set; } = "GLS";

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
