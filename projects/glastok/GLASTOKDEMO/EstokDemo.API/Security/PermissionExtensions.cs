using System.Security.Claims;
using System.Text.Json;
using EstokDemo.Shared;
using EstokDemo.Shared.DTOs;

namespace EstokDemo.API.Security;

public static class PermissionExtensions
{
    public static bool HasPermission(this ClaimsPrincipal user, Func<UserPermissionsDto, bool> check)
    {
        if (user.IsInRole(Roles.Admin))
        {
            return true;
        }

        var permissionsClaim = user.FindFirst("permissions")?.Value;
        if (string.IsNullOrWhiteSpace(permissionsClaim))
        {
            return false;
        }

        try
        {
            var permissions = JsonSerializer.Deserialize<UserPermissionsDto>(permissionsClaim);
            return permissions is not null && check(permissions);
        }
        catch
        {
            return false;
        }
    }
}
