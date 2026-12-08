using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.API.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class EInvoiceController : ControllerBase
{
    private readonly IEInvoiceOrchestrator _orchestrator;
    private readonly ILogger<EInvoiceController> _logger;

    public EInvoiceController(IEInvoiceOrchestrator orchestrator, ILogger<EInvoiceController> logger)
    {
        _orchestrator = orchestrator;
        _logger = logger;
    }

    [HttpPost("{invoiceId}/send")]
    public async Task<IActionResult> SendEInvoice(int invoiceId)
    {
        if (!User.HasPermission(p => p.CanSendEInvoice))
            return Forbid();

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var result = await _orchestrator.SendEInvoiceAsync(invoiceId, userId);

        if (!result.Success)
            return UnprocessableEntity(new { errors = result.Errors });

        return Accepted(result);
    }

    [HttpGet("{invoiceId}/status")]
    public async Task<IActionResult> GetStatus(int invoiceId)
    {
        if (!User.HasPermission(p => p.CanViewEInvoice))
            return Forbid();

        var status = await _orchestrator.GetEInvoiceStatusAsync(invoiceId);
        if (status == null)
            return NotFound(new { message = "Bu fatura için e-fatura kaydı bulunamadı." });

        return Ok(status);
    }

    [HttpPost("{invoiceId}/cancel")]
    public async Task<IActionResult> CancelEInvoice(int invoiceId, [FromBody] CancelEInvoiceRequest request)
    {
        if (!User.HasPermission(p => p.CanCancelEInvoice))
            return Forbid();

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var result = await _orchestrator.CancelEInvoiceAsync(invoiceId, request.Reason, userId);

        if (!result.Success)
            return UnprocessableEntity(new { error = result.ErrorMessage });

        return Ok(result);
    }

    [HttpGet("{invoiceId}/history")]
    public async Task<IActionResult> GetHistory(int invoiceId)
    {
        if (!User.HasPermission(p => p.CanViewEInvoice))
            return Forbid();

        var logs = await _orchestrator.GetAuditLogsAsync(invoiceId);
        return Ok(logs);
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        if (!User.HasPermission(p => p.CanViewEInvoice))
            return Forbid();

        var dashboard = await _orchestrator.GetDashboardAsync();
        return Ok(dashboard);
    }

    [HttpGet("list")]
    public async Task<IActionResult> GetList(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? status = null)
    {
        if (!User.HasPermission(p => p.CanViewEInvoice))
            return Forbid();

        var result = await _orchestrator.GetHistoryAsync(pageNumber, pageSize, status);
        return Ok(result);
    }

    [HttpPost("send-batch")]
    public async Task<IActionResult> SendBatch([FromBody] SendBatchRequest request)
    {
        if (!User.HasPermission(p => p.CanSendEInvoice))
            return Forbid();

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var results = new List<object>();

        foreach (var invoiceId in request.InvoiceIds)
        {
            var result = await _orchestrator.SendEInvoiceAsync(invoiceId, userId);
            results.Add(new
            {
                invoiceId,
                outboxId = result.OutboxId,
                status = result.Status,
                error = result.Errors.Count > 0 ? string.Join("; ", result.Errors) : null
            });
        }

        return Accepted(new { queued = results.Count(r => ((dynamic)r).error == null), results });
    }

    [HttpPost("customers/{customerId}/check-einvoice")]
    public async Task<IActionResult> CheckCustomerEInvoice(int customerId)
    {
        if (!User.HasPermission(p => p.CanViewEInvoice))
            return Forbid();

        var result = await _orchestrator.CheckCustomerEInvoiceStatusAsync(customerId);
        return Ok(result);
    }
}

public class CancelEInvoiceRequest
{
    public string Reason { get; set; } = string.Empty;
}

public class SendBatchRequest
{
    public List<int> InvoiceIds { get; set; } = new();
}
