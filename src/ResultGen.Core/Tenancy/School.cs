using ResultGen.Core.Common;

namespace ResultGen.Core.Tenancy;

/// <summary>A tenant. Not school-owned itself, so it has no SchoolId and no query filter.</summary>
public sealed class School : Entity
{
    public required string Name { get; set; }

    /// <summary>URL-friendly unique key, e.g. "greenfield-college".</summary>
    public required string Slug { get; set; }

    /// <summary>Topic mastery below this percentage is flagged as a learning gap (FR-5.2). Default 50.</summary>
    public decimal GapThreshold { get; set; } = 50m;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
