using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Interfaces;
using EstokDemo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

/// <summary>FON-18 / ÜRN-04: ölçü birimleri (adet, metre, m², kg...). Okuma herkese, değişiklik yöneticiye.</summary>
[ApiController]
[Route("api/units")]
[Authorize]
public class UnitsController : ControllerBase
{
    private readonly IUnitOfMeasureRepository _units;
    private readonly IUnitOfMeasureService _unitService;

    public UnitsController(IUnitOfMeasureRepository units, IUnitOfMeasureService unitService)
    {
        _units = units;
        _unitService = unitService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UnitOfMeasureDto>>> GetUnits(
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var units = await _units.GetAllAsync(includeInactive, cancellationToken);
        return Ok(units.Select(UnitOfMeasureService.ToDto).ToList());
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<UnitOfMeasureDto>> Create([FromBody] SaveUnitOfMeasureDto dto, CancellationToken cancellationToken) =>
        Ok(await _unitService.CreateAsync(dto, cancellationToken));

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<UnitOfMeasureDto>> Update(int id, [FromBody] SaveUnitOfMeasureDto dto, CancellationToken cancellationToken) =>
        Ok(await _unitService.UpdateAsync(id, dto, cancellationToken));
}
