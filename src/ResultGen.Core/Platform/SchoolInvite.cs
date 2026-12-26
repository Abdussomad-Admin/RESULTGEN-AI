using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Platform;

/// <summary>A one-time link that lets a school's admin choose their own password (ADR-0018). Only a hash of the secret
/// is stored, so a copy of the database does not give anyone a working link.</summary>
public sealed class SchoolInvite : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Email { get; set; }
    public required string FullName { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Null for an admin invite. Set for a password reset link: it works for exactly this teacher, parent or student.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Set once, when the password is chosen. A concurrency token, so two people cannot use one link at the same time.</summary>
    public DateTimeOffset? UsedAt { get; set; }

    /// <summary>Set when a newer link replaces this one.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }

    public School? School { get; set; }

    public bool IsOpen(DateTimeOffset now) => UsedAt is null && RevokedAt is null && ExpiresAt > now;
}
