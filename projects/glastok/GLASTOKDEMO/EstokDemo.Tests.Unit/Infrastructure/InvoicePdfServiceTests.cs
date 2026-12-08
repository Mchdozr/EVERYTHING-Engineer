using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

/// <summary>
/// FON-13 (satıcı/alıcı kimliği), FON-10 (TR tarihi) ve ÜRN-01 (demo firma yok) — PDF metni üzerinden.
/// </summary>
public sealed class InvoicePdfServiceTests
{
    private static InvoiceDto Invoice() => new()
    {
        InvoiceNumber = "FTR-2026-00042",
        CustomerName = "Örnek Müşteri",
        StatusText = "Kesildi",
        Status = 2,
        // 08.10.2026 22:30 UTC = 09.10.2026 01:30 TR
        IssueDate = new DateTime(2026, 10, 8, 22, 30, 0, DateTimeKind.Utc),
        Items =
        {
            new InvoiceItemDto { ProductCode = "LED-1", ProductName = "Led Panel", Quantity = 1, UnitPrice = 100, VatRate = 20, VatAmount = 20, LineTotal = 120 }
        },
        SubTotal = 100,
        VatTotal = 20,
        GrandTotal = 120
    };

    private static string Words(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(" ", document.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text));
    }

    [Fact]
    public void Pdf_PrintsSellerFromCompanyProfile_AndBuyerTaxIdentity()
    {
        var seller = InvoicePartyDto.FromCompany(new CompanyProfile
        {
            CompanyTitle = "Ledajans Reklam Ltd. Şti.",
            TaxNumber = "1112223334",
            TaxOffice = "Konya",
            StreetName = "Sanayi Cad.",
            BuildingNumber = "12",
            CitySubdivision = "Selçuklu",
            City = "Konya"
        });
        var buyer = InvoicePartyDto.FromCustomer(new Customer
        {
            Type = CustomerType.Corporate,
            Name = "Yetkili",
            CompanyName = "Alıcı Tabela A.Ş.",
            TaxNumber = "9998887776",
            TaxOffice = "Meram",
            Address = "Atatürk Bulvarı 5",
            District = "Meram",
            City = "Konya"
        });

        var text = Words(new InvoicePdfService().GenerateInvoicePdf(Invoice(), seller, buyer));

        Assert.Contains("Ledajans", text);
        Assert.Contains("1112223334", text);
        Assert.Contains("Alıcı", text);
        Assert.Contains("9998887776", text);
        Assert.Contains("Bulvarı", text);
        Assert.DoesNotContain("Demo", text);
        Assert.DoesNotContain("1234567890", text);
        Assert.Contains("09.10.2026", text);
        Assert.DoesNotContain("08.10.2026", text);
        Assert.Contains("bilgilendirme", text);
    }

    [Fact]
    public void Pdf_WithoutCompanyProfile_WarnsInsteadOfFakeSeller()
    {
        var text = Words(new InvoicePdfService().GenerateInvoicePdf(Invoice(), seller: null, buyer: null));

        Assert.Contains("tanımlı", text);
        Assert.Contains("Örnek", text);
        Assert.DoesNotContain("Demo", text);
    }

    [Fact]
    public void Pdf_PrintsFractionalQuantityWithUnit()
    {
        // FON-18: ondalık miktar birim sembolüyle ve Türkçe ondalık ayırıcıyla.
        var invoice = Invoice();
        invoice.Items[0] = new InvoiceItemDto
        {
            ProductCode = "SRT-1", ProductName = "Şerit LED", Quantity = 2.500m, UnitSymbol = "m",
            UnitPrice = 12.40m, VatRate = 20, VatAmount = 6.20m, LineTotal = 37.20m
        };

        var text = Words(new InvoicePdfService().GenerateInvoicePdf(invoice, seller: null, buyer: null));

        Assert.Contains("2,5 m", text);
        Assert.DoesNotContain("2,500", text);
    }
}
