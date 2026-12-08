using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface IInvoiceService
{
    Task<PagedResultDto<InvoiceDto>> GetInvoicesAsync(int pageNumber, int pageSize, int? status = null, int? customerId = null);
    Task<PagedResultDto<InvoiceDto>> GetInvoicesAsync(
        int pageNumber,
        int pageSize,
        int? status,
        int? customerId,
        CancellationToken cancellationToken);
    Task<InvoiceDto?> GetInvoiceByIdAsync(int id);
    Task<InvoiceDto?> GetInvoiceByIdAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// FON-13: PDF'teki satıcı/alıcı. Kesilmiş faturada kesim anındaki kopya; taslakta ve kopyası
    /// olmayan eski faturalarda güncel firma profili / müşteri kaydı.
    /// </summary>
    Task<(InvoicePartyDto? Seller, InvoicePartyDto? Buyer)> GetPdfPartiesAsync(int id);
    Task<InvoiceDto> CreateInvoiceAsync(CreateInvoiceDto dto, int userId);

    /// <summary>
    /// Hızlı Satış: oluştur + kes tek transaction'da; stok yetersizse hiçbir kayıt kalmaz.
    /// <paramref name="idempotencyKey"/> verilirse aynı anahtarla tekrar gelen istek ilk satışın faturasını döner.
    /// </summary>
    Task<InvoiceDto> CreateAndIssueInvoiceAsync(CreateInvoiceDto dto, int userId, string? idempotencyKey = null);
    Task<InvoiceDto> CreateInvoiceFromOrderAsync(CreateInvoiceFromOrderDto dto, int userId);
    Task IssueInvoiceAsync(int id);
    Task CancelInvoiceAsync(int id);
    Task DeleteInvoiceAsync(int id);
}
