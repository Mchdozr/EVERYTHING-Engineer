using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IInvoiceRepository
{
    Task<Invoice?> GetByIdAsync(int id);
    Task<Invoice?> GetByIdWithItemsAsync(int id);
    Task<Invoice?> GetByIdWithItemsAsync(int id, CancellationToken cancellationToken);
    Task<Invoice?> GetByIdWithItemsForUpdateAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>Faturadaki ürünlerin Id'leri (stok kilidi için, fatura yüklenmeden önce).</summary>
    Task<IReadOnlyList<int>> GetItemProductIdsAsync(int invoiceId, CancellationToken cancellationToken = default);
    Task<(IEnumerable<Invoice> Items, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, InvoiceStatus? status = null, int? customerId = null);
    Task<(IEnumerable<Invoice> Items, int TotalCount)> GetPagedAsync(
        int pageNumber,
        int pageSize,
        InvoiceStatus? status,
        int? customerId,
        CancellationToken cancellationToken);
    Task<Invoice> AddAsync(Invoice invoice);
    Task UpdateAsync(Invoice invoice);
    void Delete(Invoice invoice);
    Task<string> GenerateInvoiceNumberAsync();
    Task<bool> ExistsAsync(int id);

    /// <summary>
    /// Bir siparişe ait, iptal edilmemiş (Draft veya Issued) aktif bir fatura olup olmadığını döndürür.
    /// Siparişten fatura oluştururken aynı siparişe ikinci bir aktif fatura kesilmesini engellemek için kullanılır.
    /// </summary>
    Task<bool> HasActiveInvoiceForOrderAsync(int salesOrderId);
}
