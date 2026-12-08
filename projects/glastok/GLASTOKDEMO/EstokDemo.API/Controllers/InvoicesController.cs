using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using EstokDemo.API.Security;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InvoicesController : ControllerBase
{
    private readonly IInvoiceService _invoiceService;
    private readonly IInvoicePdfService _pdfService;
    private readonly ILogger<InvoicesController> _logger;

    public InvoicesController(
        IInvoiceService invoiceService,
        IInvoicePdfService pdfService,
        ILogger<InvoicesController> logger)
    {
        _invoiceService = invoiceService;
        _pdfService = pdfService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<InvoiceDto>>> GetInvoices(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? status = null,
        [FromQuery] int? customerId = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewInvoices))
            return Forbid();

        try
        {
            var result = await _invoiceService.GetInvoicesAsync(
                pageNumber,
                pageSize,
                status,
                customerId,
                cancellationToken);
            return Ok(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Faturalar getirilirken hata");
            return StatusCode(500, "Faturalar getirilirken bir hata oluştu.");
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<InvoiceDto>> GetInvoice(
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewInvoices))
            return Forbid();

        try
        {
            var invoice = await _invoiceService.GetInvoiceByIdAsync(id, cancellationToken);
            return invoice == null ? NotFound() : Ok(invoice);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Fatura getirilirken hata. Id: {Id}", id);
            return StatusCode(500, "Fatura getirilirken bir hata oluştu.");
        }
    }

    [HttpGet("{id}/pdf")]
    [EnableRateLimiting("PdfRateLimit")]
    public async Task<IActionResult> GetInvoicePdf(int id)
    {
        if (!User.HasPermission(p => p.CanViewInvoices))
            return Forbid();

        try
        {
            var invoice = await _invoiceService.GetInvoiceByIdAsync(id);
            if (invoice == null)
                return NotFound();

            // FON-13: satıcı ve alıcı kesim anındaki kopyadan (taslakta güncel firma profili / müşteri kaydı).
            var (seller, buyer) = await _invoiceService.GetPdfPartiesAsync(id);
            var pdfBytes = _pdfService.GenerateInvoicePdf(invoice, seller, buyer);
            return File(pdfBytes, "application/pdf", $"{invoice.InvoiceNumber}.pdf");
        }
        catch (EstokDemo.Core.Exceptions.NotFoundException ex)
        {
            // Race: invoice request ile render arasinda silindi.
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            // PDF render preconditionu (orn. WarehouseId == null) — 400 daha dogru.
            _logger.LogWarning(ex, "Fatura PDF oluşturulamadı (önkoşul). Id: {Id}", id);
            return BadRequest(ex.Message);
        }
        // Diger hatalari (FontResolverException, OOM, vb.) global middleware ele alsin.
    }

    [HttpPost]
    public async Task<ActionResult<InvoiceDto>> CreateInvoice([FromBody] CreateInvoiceDto dto)
    {
        if (!User.HasPermission(p => p.CanCreateInvoices))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var userId = GetCurrentUserId();
            var invoice = await _invoiceService.CreateInvoiceAsync(dto, userId);
            return CreatedAtAction(nameof(GetInvoice), new { id = invoice.Id }, invoice);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Fatura oluşturulurken hata");
            return StatusCode(500, "Fatura oluşturulurken bir hata oluştu.");
        }
    }

    /// <summary>
    /// Hızlı Satış (UI-02): oluştur + kes tek transaction'da. Yetersiz stokta 400 ve hiçbir kayıt
    /// (taslak fatura, numara) kalmaz.
    /// </summary>
    [HttpPost("quick-sale")]
    public async Task<ActionResult<InvoiceDto>> QuickSale(
        [FromBody] CreateInvoiceDto dto,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null)
    {
        if (!User.HasPermission(p => p.CanCreateInvoices && p.CanIssueInvoices))
            return Forbid();

        // FON-06: istemcinin tekrar gönderimlerinde aynı satış ikinci kez oluşmasın.
        if (idempotencyKey != null && (idempotencyKey.Length is < 8 or > 100 || idempotencyKey.Any(char.IsWhiteSpace)))
            return BadRequest("Idempotency-Key 8-100 karakter olmalı ve boşluk içermemeli.");

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var invoice = await _invoiceService.CreateAndIssueInvoiceAsync(dto, GetCurrentUserId(), idempotencyKey);
            return CreatedAtAction(nameof(GetInvoice), new { id = invoice.Id }, invoice);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Hızlı satış faturası oluşturulurken hata");
            return StatusCode(500, "Satış tamamlanırken bir hata oluştu.");
        }
    }

    [HttpPost("from-order")]
    public async Task<ActionResult<InvoiceDto>> CreateInvoiceFromOrder([FromBody] CreateInvoiceFromOrderDto dto)
    {
        if (!User.HasPermission(p => p.CanCreateInvoices))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var userId = GetCurrentUserId();
            var invoice = await _invoiceService.CreateInvoiceFromOrderAsync(dto, userId);
            return CreatedAtAction(nameof(GetInvoice), new { id = invoice.Id }, invoice);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Siparişten fatura oluşturulurken hata");
            return StatusCode(500, "Siparişten fatura oluşturulurken bir hata oluştu.");
        }
    }

    [HttpPut("{id}/issue")]
    public async Task<IActionResult> IssueInvoice(int id)
    {
        if (!User.HasPermission(p => p.CanIssueInvoices))
            return Forbid();

        try
        {
            await _invoiceService.IssueInvoiceAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex) when (IsNotFoundMessage(ex.Message))
        {
            // "Fatura bulunamadı." semantik olarak 404, 400 degil.
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Fatura kesilirken hata. Id: {Id}", id);
            return StatusCode(500, "Fatura kesilirken bir hata oluştu.");
        }
    }

    [HttpPut("{id}/cancel")]
    public async Task<IActionResult> CancelInvoice(int id)
    {
        if (!User.HasPermission(p => p.CanCancelInvoices))
            return Forbid();

        try
        {
            await _invoiceService.CancelInvoiceAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex) when (IsNotFoundMessage(ex.Message))
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Fatura iptal edilirken hata. Id: {Id}", id);
            return StatusCode(500, "Fatura iptal edilirken bir hata oluştu.");
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteInvoice(int id)
    {
        // Yetki: Draft fatura silme, iptal ile ayni semantik (geri alma) — CanCancelInvoices kullanilir.
        // Ayri bir izin bayragi eklemek User/template/PermissionService/UsersController yayilimi
        // gerektirir; kapsam disi tutuldu.
        if (!User.HasPermission(p => p.CanCancelInvoices))
            return Forbid();

        try
        {
            await _invoiceService.DeleteInvoiceAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex) when (IsNotFoundMessage(ex.Message))
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Fatura silinirken hata. Id: {Id}", id);
            return StatusCode(500, "Fatura silinirken bir hata oluştu.");
        }
    }

    // "Fatura bulunamadı." gibi mesajlar HTTP semantiginde 404'e karsilik gelir.
    // Servis bugun NotFoundException firlatmiyor; kontrol mesaj uzerinden yapiliyor.
    private static bool IsNotFoundMessage(string? message)
        => !string.IsNullOrEmpty(message)
            && (message.Contains("bulunamadı", StringComparison.OrdinalIgnoreCase)
                || message.Contains("bulunamadi", StringComparison.OrdinalIgnoreCase));

    private int GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        return int.TryParse(userIdClaim, out var id) ? id : 0;
    }
}
