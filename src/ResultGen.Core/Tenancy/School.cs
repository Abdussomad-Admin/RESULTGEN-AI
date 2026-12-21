using ResultGen.Core.Common;

namespace ResultGen.Core.Tenancy;

/// <summary>A tenant. Not school-owned itself, so it has no SchoolId and no query filter.</summary>
public sealed class School : Entity
{
    public required string Name { get; set; }

    /// <summary>URL-friendly unique key, e.g. "greenfield-college".</summary>
    public required string Slug { get; set; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
