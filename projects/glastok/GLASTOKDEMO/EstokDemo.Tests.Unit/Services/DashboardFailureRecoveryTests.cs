using System.Net;
using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class DashboardFailureRecoveryTests
{
    [Fact]
    public void UnauthorizedAfterBackground_IsRetriedBeforeSessionError()
    {
        var unauthorized = new HttpRequestException("401", null, HttpStatusCode.Unauthorized);

        Assert.False(UiErrorHelper.IsTransientConnectivityFailure(unauthorized));
        Assert.True(UiErrorHelper.IsRecoverableDashboardFailure(unauthorized));
        Assert.True(UiErrorHelper.IsRecoverableDashboardFailure(
            new Exception("Dashboard özeti alınırken hata oluştu", unauthorized)));
        Assert.True(UiErrorHelper.IsRecoverableDashboardFailure(new TimeoutException("süre doldu")));
    }
}
