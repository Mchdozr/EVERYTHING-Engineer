using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;

namespace EstokDemo.Application.Services;

public interface IUblTrXmlBuilder
{
    XmlBuildResult Build(Invoice invoice, CompanyProfile seller, Customer buyer, EInvoiceScenario scenario);
}

public record XmlBuildResult(bool Success, string? Xml, List<string> Errors, List<string> Warnings);
