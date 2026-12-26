using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Scans;

public enum ScanStatus { Reading, NeedsReview, Imported, Discarded }

/// <summary>
/// A photo or PDF of a printed score sheet and what the AI read from it (ADR-0021). It is only ever a proposal: a mark is
/// saved when a person approves it. The file and the reading are deleted at that moment, because they hold names and marks.
/// </summary>
public sealed class ScannedSheet : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid AssessmentId { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }

    /// <summary>In the database, never at a public address. Null once the sheet is imported or discarded.</summary>
    public byte[]? Content { get; set; }

    /// <summary>The model's reading (jsonb), after the format check. Null once the sheet is imported or discarded.</summary>
    public string? ReadingJson { get; set; }
    public string? Model { get; set; }

    /// <summary>A concurrency token, so one sheet cannot be imported twice at the same time.</summary>
    public ScanStatus Status { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    public Assessment? Assessment { get; set; }
}
