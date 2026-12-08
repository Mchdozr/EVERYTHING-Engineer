using System.Security.Claims;
using EstokDemo.API.Controllers;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Controllers;

public sealed class DashboardControllerTests
{
    [Fact]
    public async Task Summary_ShouldForbid_WhenDashboardPermissionIsMissing()
    {
        var service = new Mock<IDashboardService>();
        var controller = CreateController(service, new UserPermissionsDto { CanViewDashboard = false });

        var result = await controller.Summary();

        Assert.IsType<ForbidResult>(result.Result);
        service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Summary_ShouldPassSectionPermissionsAndRequestAborted()
    {
        var expected = new DashboardSummaryDto();
        var service = new Mock<IDashboardService>();
        var cancellation = new CancellationTokenSource();
        var permissions = new UserPermissionsDto
        {
            CanViewDashboard = true,
            CanViewProducts = true,
            CanViewWarehouses = false,
            CanViewCategories = true,
            CanViewReports = false,
            CanViewStockMovements = true
        };
        service
            .Setup(x => x.GetSummaryAsync(
                new DashboardPermissions(true, false, true, false, true),
                cancellation.Token))
            .ReturnsAsync(expected);
        var controller = CreateController(service, permissions, cancellation.Token);

        var result = await controller.Summary();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(expected, ok.Value);
        service.VerifyAll();
    }

    private static DashboardController CreateController(
        Mock<IDashboardService> service,
        UserPermissionsDto permissions,
        CancellationToken cancellationToken = default)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "tester"),
            new Claim("permissions", System.Text.Json.JsonSerializer.Serialize(permissions))
        ], "test");
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity),
            RequestAborted = cancellationToken
        };

        return new DashboardController(service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }
}
