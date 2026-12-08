using EstokDemo.Application.DTOs;
using EstokDemo.Infrastructure.Services;
using EstokDemo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

/// <summary>ÜRN-05: ilk kurulum sihirbazı (yalnızca yönetici).</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Admin)]
public class SetupController : ControllerBase
{
    private readonly SetupStatusService _setupStatusService;

    public SetupController(SetupStatusService setupStatusService)
    {
        _setupStatusService = setupStatusService;
    }

    [HttpGet("status")]
    public async Task<ActionResult<SetupStatusDto>> GetStatus(CancellationToken cancellationToken) =>
        Ok(await _setupStatusService.GetAsync(cancellationToken));
}
