using EstokDemo.API.Security;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class DashboardController : ControllerBase
{
    private readonly IDashboardService dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        this.dashboardService = dashboardService;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryDto>> Summary()
    {
        if (!User.HasPermission(permission => permission.CanViewDashboard))
            return Forbid();

        var permissions = new DashboardPermissions(
            CanViewProducts: User.HasPermission(permission => permission.CanViewProducts),
            CanViewWarehouses: User.HasPermission(permission => permission.CanViewWarehouses),
            CanViewCategories: User.HasPermission(permission => permission.CanViewCategories),
            CanViewReports: User.HasPermission(permission => permission.CanViewReports),
            CanViewStockMovements: User.HasPermission(permission => permission.CanViewStockMovements));

        var summary = await dashboardService.GetSummaryAsync(
            permissions,
            HttpContext.RequestAborted);
        return Ok(summary);
    }
}
