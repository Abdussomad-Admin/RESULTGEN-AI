using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using ResultGen.Core.Identity;

namespace ResultGen.Api.Authorization;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

/// <summary>Creates a policy for any "permission:xyz" name, so we never register 14 policies by hand.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            var permission = policyName[HasPermissionAttribute.PolicyPrefix.Length..];
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permission))
                .Build();
        }

        return await base.GetPolicyAsync(policyName);
    }
}

/// <summary>Succeeds when the signed-in user's school role grants the permission (any scope).</summary>
public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var hasSchool = context.User.HasClaim(c => c.Type == ResultGenClaimTypes.SchoolId);
        var roleValue = context.User.FindFirst(ResultGenClaimTypes.Role)?.Value;

        if (hasSchool &&
            Enum.TryParse<SchoolRole>(roleValue, out var role) &&
            RolePermissions.Has(role, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public static class Policies
{
    /// <summary>Any signed-in member of a school (used for reference data such as classes and subjects).</summary>
    public const string SchoolMember = "SchoolMember";

    /// <summary>The platform owner, who belongs to no school (ADR-0018).</summary>
    public const string PlatformOwner = "PlatformOwner";
}
