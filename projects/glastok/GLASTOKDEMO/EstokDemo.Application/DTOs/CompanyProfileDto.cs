using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class CompanyProfileDto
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
    public string? GatewayBaseUrl { get; set; }
    public bool IsProduction { get; set; }
    public string InvoiceSeriesPrefix { get; set; } = "GLS";
    public bool IsActive { get; set; }
}

public class UpdateCompanyProfileRequest
{
    [Required, StringLength(11, MinimumLength = 10)]
    public string TaxNumber { get; set; } = string.Empty;

    [Required, StringLength(300)]
    public string CompanyTitle { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string TaxOffice { get; set; } = string.Empty;

    [StringLength(200)]
    public string? StreetName { get; set; }

    [StringLength(20)]
    public string? BuildingNumber { get; set; }

    [StringLength(100)]
    public string? CitySubdivision { get; set; }

    [Required, StringLength(100)]
    public string City { get; set; } = string.Empty;

    [StringLength(10)]
    public string? PostalZone { get; set; }

    [Required, StringLength(50)]
    public string EInvoiceIntegrator { get; set; } = "Mock";

    [StringLength(100)]
    public string? SenderAlias { get; set; }

    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? ApiKey { get; set; }

    [StringLength(500)]
    public string? GatewayBaseUrl { get; set; }

    public bool IsProduction { get; set; }

    [Required, StringLength(3, MinimumLength = 3)]
    public string InvoiceSeriesPrefix { get; set; } = "GLS";
}

/// <summary>
/// GÜV-17: aydınlatma metnindeki veri sorumlusu kimliği. Yalnızca faturada da yer alan bilgiler;
/// tüm oturum açmış kullanıcılara açıktır (entegratör ayarları yok).
/// </summary>
public class CompanyProfileSummaryDto
{
    public string CompanyTitle { get; set; } = string.Empty;
    public string TaxNumber { get; set; } = string.Empty;
    public string TaxOffice { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
}
