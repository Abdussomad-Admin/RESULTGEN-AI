using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Identity;

/// <summary>Links a user to a school with a role. Unique per (SchoolId, UserId).</summary>
public sealed class SchoolMembership : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid UserId { get; set; }
    public SchoolRole Role { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public AppUser? User { get; set; }
    public School? School { get; set; }
}
