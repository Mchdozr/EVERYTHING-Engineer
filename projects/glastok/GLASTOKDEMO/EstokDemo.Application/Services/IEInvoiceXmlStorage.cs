namespace EstokDemo.Application.Services;

public interface IEInvoiceXmlStorage
{
    Task<string> SaveOutgoingXmlAsync(Guid invoiceUuid, string xml);
    Task<string> SaveResponseXmlAsync(Guid invoiceUuid, string xml);
    Task<string?> ReadXmlAsync(string path);
}
