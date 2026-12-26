using Microsoft.AspNetCore.Identity;

namespace ResultGen.Core.Identity;

/// <summary>A person who can sign in. Not school-owned: a user joins schools through SchoolMembership.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = string.Empty;

    /// <summary>The platform owner (ADR-0018): creates schools and invites their admins. Set only from configuration at start-up.</summary>
    public bool IsPlatformAdmin { get; set; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
