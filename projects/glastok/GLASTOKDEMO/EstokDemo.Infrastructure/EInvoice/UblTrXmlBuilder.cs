using System.Xml.Linq;
using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;

namespace EstokDemo.Infrastructure.EInvoice;

public class UblTrXmlBuilder : IUblTrXmlBuilder
{
    private static readonly XNamespace Ubl = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    public XmlBuildResult Build(Invoice invoice, CompanyProfile seller, Customer buyer, EInvoiceScenario scenario)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(seller.TaxNumber))
            errors.Add("Satıcı VKN/TCKN bilgisi eksik.");
        if (string.IsNullOrWhiteSpace(buyer.TaxNumber))
            errors.Add("Alıcı VKN/TCKN bilgisi eksik.");
        if (!invoice.Items.Any())
            errors.Add("Faturada kalem bulunmuyor.");
        if (invoice.EInvoiceUuid == null || invoice.EInvoiceUuid == Guid.Empty)
            errors.Add("Fatura UUID'si atanmamış.");

        if (errors.Count > 0)
            return new XmlBuildResult(false, null, errors, warnings);

        var profileId = scenario switch
        {
            EInvoiceScenario.TicariFatura => "TICARIFATURA",
            EInvoiceScenario.TemelFatura => "TEMELFATURA",
            EInvoiceScenario.EArsiv => "EARSIV",
            _ => "TEMELFATURA"
        };

        var invoiceTypeCode = invoice.Type == InvoiceType.Return ? "IADE" : "SATIS";

        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ubl + "Invoice",
                new XAttribute(XNamespace.Xmlns + "cac", Cac.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "cbc", Cbc.NamespaceName),
                BuildHeader(invoice, profileId, invoiceTypeCode),
                BuildSupplierParty(seller),
                BuildCustomerParty(buyer),
                BuildTaxTotal(invoice),
                BuildMonetaryTotal(invoice),
                BuildInvoiceLines(invoice)
            )
        );

        return new XmlBuildResult(true, doc.ToString(), errors, warnings);
    }

    private static IEnumerable<XElement> BuildHeader(Invoice invoice, string profileId, string invoiceTypeCode)
    {
        yield return new XElement(Cbc + "UBLVersionID", "2.1");
        yield return new XElement(Cbc + "CustomizationID", "TR1.2");
        yield return new XElement(Cbc + "ProfileID", profileId);
        yield return new XElement(Cbc + "ID", invoice.InvoiceNumber);
        yield return new XElement(Cbc + "CopyIndicator", "false");
        yield return new XElement(Cbc + "UUID", invoice.EInvoiceUuid.ToString());
        yield return new XElement(Cbc + "IssueDate", invoice.IssueDate.ToString("yyyy-MM-dd"));
        yield return new XElement(Cbc + "IssueTime", invoice.IssueDate.ToString("HH:mm:ss"));
        yield return new XElement(Cbc + "InvoiceTypeCode", invoiceTypeCode);
        yield return new XElement(Cbc + "DocumentCurrencyCode", "TRY");
        yield return new XElement(Cbc + "LineCountNumeric", invoice.Items.Count);

        if (!string.IsNullOrWhiteSpace(invoice.Notes))
            yield return new XElement(Cbc + "Note", invoice.Notes);
    }

    private static XElement BuildSupplierParty(CompanyProfile seller)
    {
        return new XElement(Cac + "AccountingSupplierParty",
            new XElement(Cac + "Party",
                new XElement(Cac + "PartyIdentification",
                    new XElement(Cbc + "ID",
                        new XAttribute("schemeID", seller.TaxNumber.Length == 11 ? "TCKN" : "VKN"),
                        seller.TaxNumber)),
                new XElement(Cac + "PartyName",
                    new XElement(Cbc + "Name", seller.CompanyTitle)),
                BuildAddress(seller.StreetName, seller.BuildingNumber, seller.CitySubdivision, seller.City, seller.PostalZone, seller.Country),
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "Name", seller.TaxOffice)))
            )
        );
    }

    private static XElement BuildCustomerParty(Customer buyer)
    {
        var schemeId = buyer.TaxNumber?.Length == 11 ? "TCKN" : "VKN";

        return new XElement(Cac + "AccountingCustomerParty",
            new XElement(Cac + "Party",
                new XElement(Cac + "PartyIdentification",
                    new XElement(Cbc + "ID",
                        new XAttribute("schemeID", schemeId),
                        buyer.TaxNumber ?? "")),
                new XElement(Cac + "PartyName",
                    new XElement(Cbc + "Name", buyer.DisplayName)),
                BuildAddress(buyer.Address, null, buyer.District, buyer.City, buyer.PostalCode, "Türkiye"),
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "Name", buyer.TaxOffice ?? "")))
            )
        );
    }

    private static XElement BuildAddress(string? street, string? building, string? district, string? city, string? postalZone, string? country)
    {
        var address = new XElement(Cac + "PostalAddress");
        if (!string.IsNullOrWhiteSpace(street))
            address.Add(new XElement(Cbc + "StreetName", street));
        if (!string.IsNullOrWhiteSpace(building))
            address.Add(new XElement(Cbc + "BuildingNumber", building));
        if (!string.IsNullOrWhiteSpace(district))
            address.Add(new XElement(Cbc + "CitySubdivisionName", district));
        if (!string.IsNullOrWhiteSpace(city))
            address.Add(new XElement(Cbc + "CityName", city));
        if (!string.IsNullOrWhiteSpace(postalZone))
            address.Add(new XElement(Cbc + "PostalZone", postalZone));
        address.Add(new XElement(Cac + "Country",
            new XElement(Cbc + "Name", country ?? "Türkiye")));
        return address;
    }

    private static XElement BuildTaxTotal(Invoice invoice)
    {
        var taxTotal = new XElement(Cac + "TaxTotal",
            new XElement(Cbc + "TaxAmount",
                new XAttribute("currencyID", "TRY"),
                invoice.VatTotal.ToString("F2")));

        var taxGroups = invoice.Items
            .GroupBy(i => i.VatRate)
            .Select(g => new
            {
                Rate = g.Key,
                TaxableAmount = g.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2, MidpointRounding.ToEven) - i.DiscountAmount),
                TaxAmount = g.Sum(i => i.VatAmount)
            });

        foreach (var group in taxGroups)
        {
            taxTotal.Add(new XElement(Cac + "TaxSubtotal",
                new XElement(Cbc + "TaxableAmount",
                    new XAttribute("currencyID", "TRY"),
                    group.TaxableAmount.ToString("F2")),
                new XElement(Cbc + "TaxAmount",
                    new XAttribute("currencyID", "TRY"),
                    group.TaxAmount.ToString("F2")),
                new XElement(Cbc + "Percent", group.Rate.ToString("F2")),
                new XElement(Cac + "TaxCategory",
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "TaxTypeCode", "0015"),
                        new XElement(Cbc + "Name", "KDV")))
            ));
        }

        return taxTotal;
    }

    private static XElement BuildMonetaryTotal(Invoice invoice)
    {
        var taxExclusive = invoice.SubTotal - invoice.DiscountTotal;
        return new XElement(Cac + "LegalMonetaryTotal",
            new XElement(Cbc + "LineExtensionAmount",
                new XAttribute("currencyID", "TRY"),
                invoice.SubTotal.ToString("F2")),
            new XElement(Cbc + "TaxExclusiveAmount",
                new XAttribute("currencyID", "TRY"),
                taxExclusive.ToString("F2")),
            new XElement(Cbc + "TaxInclusiveAmount",
                new XAttribute("currencyID", "TRY"),
                invoice.GrandTotal.ToString("F2")),
            new XElement(Cbc + "AllowanceTotalAmount",
                new XAttribute("currencyID", "TRY"),
                invoice.DiscountTotal.ToString("F2")),
            new XElement(Cbc + "PayableAmount",
                new XAttribute("currencyID", "TRY"),
                invoice.GrandTotal.ToString("F2"))
        );
    }

    private static IEnumerable<XElement> BuildInvoiceLines(Invoice invoice)
    {
        int lineNumber = 1;
        foreach (var item in invoice.Items)
        {
            var baseAmount = Math.Round(item.Quantity * item.UnitPrice, 2, MidpointRounding.ToEven);
            var afterDiscount = baseAmount - item.DiscountAmount;

            yield return new XElement(Cac + "InvoiceLine",
                new XElement(Cbc + "ID", lineNumber++),
                new XElement(Cbc + "InvoicedQuantity",
                    new XAttribute("unitCode", "C62"),
                    item.Quantity),
                new XElement(Cbc + "LineExtensionAmount",
                    new XAttribute("currencyID", "TRY"),
                    afterDiscount.ToString("F2")),
                item.DiscountAmount > 0
                    ? new XElement(Cac + "AllowanceCharge",
                        new XElement(Cbc + "ChargeIndicator", "false"),
                        new XElement(Cbc + "MultiplierFactorNumeric", (item.DiscountRate / 100m).ToString("F4")),
                        new XElement(Cbc + "Amount",
                            new XAttribute("currencyID", "TRY"),
                            item.DiscountAmount.ToString("F2")),
                        new XElement(Cbc + "BaseAmount",
                            new XAttribute("currencyID", "TRY"),
                            baseAmount.ToString("F2")))
                    : null!,
                new XElement(Cac + "TaxTotal",
                    new XElement(Cbc + "TaxAmount",
                        new XAttribute("currencyID", "TRY"),
                        item.VatAmount.ToString("F2")),
                    new XElement(Cac + "TaxSubtotal",
                        new XElement(Cbc + "TaxableAmount",
                            new XAttribute("currencyID", "TRY"),
                            afterDiscount.ToString("F2")),
                        new XElement(Cbc + "TaxAmount",
                            new XAttribute("currencyID", "TRY"),
                            item.VatAmount.ToString("F2")),
                        new XElement(Cbc + "Percent", item.VatRate.ToString("F2")),
                        new XElement(Cac + "TaxCategory",
                            new XElement(Cac + "TaxScheme",
                                new XElement(Cbc + "TaxTypeCode", "0015"),
                                new XElement(Cbc + "Name", "KDV"))))),
                new XElement(Cac + "Item",
                    new XElement(Cbc + "Name", item.ProductName),
                    !string.IsNullOrWhiteSpace(item.ProductCode)
                        ? new XElement(Cac + "SellersItemIdentification",
                            new XElement(Cbc + "ID", item.ProductCode))
                        : null!),
                new XElement(Cac + "Price",
                    new XElement(Cbc + "PriceAmount",
                        new XAttribute("currencyID", "TRY"),
                        item.UnitPrice.ToString("F2")))
            );
        }
    }
}
