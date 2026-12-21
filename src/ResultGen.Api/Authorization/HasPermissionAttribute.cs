using Microsoft.AspNetCore.Authorization;

namespace ResultGen.Api.Authorization;

/// <summary>
/// [HasPermission("students.manage")] on a controller or action. Encodes the permission into a policy name
/// that <see cref="PermissionPolicyProvider"/> turns into a policy on demand.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(string permission)
    : AuthorizeAttribute(PolicyPrefix + permission)
{
    public const string PolicyPrefix = "permission:";

    public string Permission { get; } = permission;
}
