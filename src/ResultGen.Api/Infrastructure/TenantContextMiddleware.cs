using System.Security.Claims;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Api.Infrastructure;

/// <summary>
/// Copies the school, user and role from the authenticated cookie's claims into the scoped TenantContext.
/// The school always comes from the server-issued cookie, never from the URL or request body.
/// </summary>
public sealed class TenantContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, TenantContext tenant)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            Guid? userId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
            Guid? schoolId = Guid.TryParse(user.FindFirstValue(ResultGenClaimTypes.SchoolId), out var sid) ? sid : null;
            SchoolRole? role = Enum.TryParse<SchoolRole>(user.FindFirstValue(ResultGenClaimTypes.Role), out var r) ? r : null;
            tenant.Set(schoolId, userId, role);
        }

        await next(context);
    }
}
