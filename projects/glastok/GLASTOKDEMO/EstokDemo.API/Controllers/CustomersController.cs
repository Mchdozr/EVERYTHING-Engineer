using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EstokDemo.API.Security;
using EstokDemo.API.Middleware;
using EstokDemo.Infrastructure.Services;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CustomersController : ControllerBase
{
    private static readonly JsonSerializerOptions ExportJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly ICustomerService _customerService;
    private readonly CustomerPrivacyService _privacyService;
    private readonly ILogger<CustomersController> _logger;

    public CustomersController(
        ICustomerService customerService,
        CustomerPrivacyService privacyService,
        ILogger<CustomersController> logger)
    {
        _customerService = customerService;
        _privacyService = privacyService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<CustomerDto>>> GetCustomers(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewCustomers))
            return Forbid();

        try
        {
            var result = await _customerService.GetCustomersAsync(
                pageNumber,
                pageSize,
                search,
                cancellationToken);
            return Ok(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteriler getirilirken hata");
            return StatusCode(500, "Müşteriler getirilirken bir hata oluştu.");
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<CustomerDto>> GetCustomer(int id)
    {
        if (!User.HasPermission(p => p.CanViewCustomers))
            return Forbid();

        try
        {
            var customer = await _customerService.GetCustomerByIdAsync(id);
            return customer == null ? NotFound() : Ok(customer);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteri getirilirken hata. Id: {Id}", id);
            return StatusCode(500, "Müşteri getirilirken bir hata oluştu.");
        }
    }

    [HttpGet("search")]
    public async Task<ActionResult<IEnumerable<CustomerDto>>> SearchCustomers(
        [FromQuery] string? term = null,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!User.HasPermission(p => p.CanViewCustomers))
            return Forbid();

        try
        {
            var customers = await _customerService.SearchCustomersAsync(
                term ?? string.Empty,
                Math.Min(pageSize, 50),
                cancellationToken);
            return Ok(customers);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteri aranırken hata");
            return StatusCode(500, "Müşteri aranırken bir hata oluştu.");
        }
    }

    [HttpGet("active")]
    public async Task<ActionResult<IEnumerable<CustomerDto>>> GetActiveCustomers()
    {
        if (!User.HasPermission(p => p.CanViewCustomers))
            return Forbid();

        try
        {
            var customers = await _customerService.GetActiveCustomersAsync();
            return Ok(customers);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Aktif müşteriler getirilirken hata");
            return StatusCode(500, "Aktif müşteriler getirilirken bir hata oluştu.");
        }
    }

    [HttpPost]
    public async Task<ActionResult<CustomerDto>> CreateCustomer([FromBody] CreateCustomerDto dto)
    {
        if (!User.HasPermission(p => p.CanEditCustomers))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var customer = await _customerService.CreateCustomerAsync(dto);
            return CreatedAtAction(nameof(GetCustomer), new { id = customer.Id }, customer);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteri oluşturulurken hata");
            return StatusCode(500, "Müşteri oluşturulurken bir hata oluştu.");
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCustomer(int id, [FromBody] UpdateCustomerDto dto)
    {
        if (!User.HasPermission(p => p.CanEditCustomers))
            return Forbid();

        try
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            await _customerService.UpdateCustomerAsync(id, dto);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteri güncellenirken hata. Id: {Id}", id);
            return StatusCode(500, "Müşteri güncellenirken bir hata oluştu.");
        }
    }

    /// <summary>
    /// GÜV-17 (KVKK md. 11 başvurusu): müşterinin işlenen kişisel verileri (kayıt, siparişler ve teslimat
    /// adresleri, faturalar, kayıt değişiklikleri) JSON dosyası olarak. Dışa aktarma denetim kaydına yazılır.
    /// </summary>
    [HttpGet("{id}/personal-data")]
    public async Task<IActionResult> ExportPersonalData(int id, CancellationToken cancellationToken)
    {
        if (!User.HasPermission(p => p.CanViewCustomers))
            return Forbid();

        var data = await _privacyService.ExportAsync(id, cancellationToken);
        return File(JsonSerializer.SerializeToUtf8Bytes(data, ExportJson), "application/json",
            $"kisisel-veri-musteri-{id}.json");
    }

    /// <summary>
    /// GÜV-17 (KVKK silme talebi): kişisel verileri geri döndürülemez biçimde anonimleştirir. Kesilmiş
    /// faturası olan müşteri için vergi mevzuatı gereği 400 döner (yalnızca pasifleştirilebilir).
    /// </summary>
    [HttpPost("{id}/anonymize")]
    public async Task<IActionResult> AnonymizeCustomer(int id, CancellationToken cancellationToken)
    {
        if (!User.HasPermission(p => p.CanDeleteCustomers))
            return Forbid();

        await _privacyService.AnonymizeAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCustomer(int id)
    {
        if (!User.HasPermission(p => p.CanDeleteCustomers))
            return Forbid();

        try
        {
            await _customerService.DeleteCustomerAsync(id);
            return NoContent();
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Müşteri silinirken hata. Id: {Id}", id);
            return StatusCode(500, "Müşteri silinirken bir hata oluştu.");
        }
    }
}
