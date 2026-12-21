using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Identity;

/// <summary>Service-level permission checks. Endpoints check the permission too ([HasPermission]);
/// services additionally need the scope (School, Assigned, Linked) to decide which records to show.</summary>
public static class AccessGuard
{
    public static PermissionScope RequireScope(this ITenantContext tenant, string permission)
    {
        if (tenant.SchoolId is null || tenant.Role is not { } role)
        {
            throw new ForbiddenException("You are not a member of a school.");
        }

        if (!RolePermissions.TryGetScope(role, permission, out var scope))
        {
            throw new ForbiddenException($"Your role does not have the '{permission}' permission.");
        }

        return scope;
    }

    public static Guid RequireUserId(this ITenantContext tenant) =>
        tenant.UserId ?? throw new ForbiddenException("You are not signed in.");
}
