using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

/// <summary>
/// ÜRN-04: işletme ayarları. Okuma tüm kullanıcılara (arayüz KDV seçenekleri, para birimi ve saat
/// dilimi için), değişiklik yalnızca yöneticiye.
/// </summary>
[ApiController]
[Route("api/settings/business")]
[Authorize]
public class BusinessSettingsController : ControllerBase
{
    private readonly IBusinessSettingsService _settings;

    public BusinessSettingsController(IBusinessSettingsService settings)
    {
        _settings = settings;
    }

    [HttpGet]
    public async Task<ActionResult<BusinessSettingsDto>> Get(CancellationToken cancellationToken) =>
        Ok(await _settings.GetAsync(cancellationToken));

    [HttpPut]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<BusinessSettingsDto>> Update([FromBody] BusinessSettingsDto dto, CancellationToken cancellationToken) =>
        Ok(await _settings.UpdateAsync(dto, cancellationToken));
}
