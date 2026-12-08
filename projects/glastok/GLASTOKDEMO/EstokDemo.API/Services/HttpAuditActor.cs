using System.Security.Claims;
using EstokDemo.Infrastructure.Auditing;

namespace EstokDemo.API.Services;

/// <summary>Denetim kaydı için isteği yapan kullanıcı ve IP (AuditLogService ile aynı kurallar).</summary>
public sealed class HttpAuditActor : IAuditActor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpAuditActor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public AuditActorInfo Current
    {
        get
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext is null)
                return AuditActorInfo.System;

            var user = httpContext.User;
            if (user.Identity?.IsAuthenticated != true)
                return new AuditActorInfo("anonymous", null, httpContext.Connection.RemoteIpAddress?.ToString());

            var username = user.FindFirstValue(ClaimTypes.Name) ?? user.FindFirstValue("unique_name") ?? "unknown";
            var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("nameid");
            int? userId = int.TryParse(userIdClaim, out var parsed) ? parsed : null;
            // X-Forwarded-For'a güvenilmez (AuditLogService ile aynı); ForwardedHeaders RemoteIpAddress'i düzeltir.
            return new AuditActorInfo(username, userId, httpContext.Connection.RemoteIpAddress?.ToString());
        }
    }
}
