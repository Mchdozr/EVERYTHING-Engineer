using EstokDemo.Application.Services;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice;

public class EInvoiceXmlStorage : IEInvoiceXmlStorage
{
    private readonly string _basePath;
    private readonly ILogger<EInvoiceXmlStorage> _logger;

    public EInvoiceXmlStorage(ILogger<EInvoiceXmlStorage> logger)
    {
        _basePath = Path.Combine(AppContext.BaseDirectory, "einvoice-storage");
        _logger = logger;
    }

    public async Task<string> SaveOutgoingXmlAsync(Guid invoiceUuid, string xml)
    {
        var dir = GetDirectory(invoiceUuid);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "outgoing.xml");
        await File.WriteAllTextAsync(path, xml);
        _logger.LogDebug("e-Fatura XML kaydedildi: {Path}", path);
        return path;
    }

    public async Task<string> SaveResponseXmlAsync(Guid invoiceUuid, string xml)
    {
        var dir = GetDirectory(invoiceUuid);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "response.xml");
        await File.WriteAllTextAsync(path, xml);
        return path;
    }

    public async Task<string?> ReadXmlAsync(string path)
    {
        if (!File.Exists(path)) return null;
        return await File.ReadAllTextAsync(path);
    }

    private string GetDirectory(Guid invoiceUuid)
    {
        var now = DateTime.UtcNow;
        return Path.Combine(_basePath, now.Year.ToString(), now.Month.ToString("D2"), invoiceUuid.ToString("N"));
    }
}
