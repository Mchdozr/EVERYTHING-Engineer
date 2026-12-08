using System.Text.Encodings.Web;
using System.Text.Json;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.DTOs;

/// <summary>
/// Fatura PDF'indeki satıcı / alıcı kimliği (FON-13). Yalnızca sunucuda PDF üretiminde kullanılır;
/// fatura JSON yanıtına müşteri kişisel verisi eklenmez (InvoiceMappingProfile notu).
/// </summary>
public sealed class InvoicePartyDto
{
    public string Title { get; init; } = string.Empty;
    public string? TaxNumber { get; init; }
    public string? TaxOffice { get; init; }
    public IReadOnlyList<string> AddressLines { get; init; } = Array.Empty<string>();
    public string? Phone { get; init; }

    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Faturaya kesim anında yazılan kopya (Invoice.SellerSnapshotJson / BuyerSnapshotJson).</summary>
    public string ToSnapshotJson() => JsonSerializer.Serialize(this, SnapshotOptions);

    public static InvoicePartyDto? FromSnapshotJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<InvoicePartyDto>(json, SnapshotOptions);

    public static InvoicePartyDto FromCompany(CompanyProfile company) => new()
    {
        Title = company.CompanyTitle,
        TaxNumber = company.TaxNumber,
        TaxOffice = company.TaxOffice,
        AddressLines = Lines(
            Join(" ", company.StreetName, company.BuildingNumber),
            Join(" ", company.PostalZone, Join(" / ", company.CitySubdivision, company.City)),
            company.Country)
    };

    public static InvoicePartyDto FromCustomer(Customer customer) => new()
    {
        Title = customer.DisplayName,
        TaxNumber = customer.TaxNumber,
        TaxOffice = customer.TaxOffice,
        AddressLines = Lines(
            customer.Address,
            Join(" ", customer.PostalCode, Join(" / ", customer.District, customer.City))),
        Phone = customer.Phone
    };

    private static string? Join(string separator, params string?[] parts)
    {
        var joined = string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return joined.Length == 0 ? null : joined;
    }

    private static IReadOnlyList<string> Lines(params string?[] lines)
        => lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim()).ToArray();
}
