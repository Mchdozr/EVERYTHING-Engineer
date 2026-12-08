using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface IInvoicePdfService
{
    /// <param name="seller">Firma profili; tanımlı değilse PDF'te uyarı basılır (sabit demo firma yok).</param>
    /// <param name="buyer">Müşteri kimliği; yoksa yalnızca fatura üzerindeki müşteri adı basılır.</param>
    byte[] GenerateInvoicePdf(InvoiceDto invoice, InvoicePartyDto? seller, InvoicePartyDto? buyer);
}
