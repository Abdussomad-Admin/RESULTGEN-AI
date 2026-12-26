using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

/// <summary>A learning path for one student and subject. Saved Pending: the student and parents see nothing until a
/// teacher or admin approves it (ADR-0009). The current wording is in the columns and <see cref="Activities"/>; the
/// agent's original reply is kept in OutputJson.</summary>
public sealed class LearningPath : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid StudentId { get; set; }
    public RecommendationStatus Status { get; set; }
    public required string Summary { get; set; }
    public required string Limitations { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly ReassessmentDate { get; set; }

    public required string PromptVersion { get; set; }
    public required string Model { get; set; }
    public string? FallbackFromModel { get; set; }
    public required string OutputJson { get; set; }
    public required string EvidenceJson { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }

    public List<LearningPathActivity> Activities { get; set; } = [];
}

public enum PathItemKind
{
    Objective,
    Activity,
    PracticeQuestion,
    Resource,
    Target,
}

/// <summary>One line of a learning path: an objective, activity, practice question, resource or weekly target.</summary>
public sealed class LearningPathActivity : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid LearningPathId { get; set; }
    public Guid TopicId { get; set; }
    public int Week { get; set; }
    public int Order { get; set; }
    public PathItemKind Kind { get; set; }
    public required string Difficulty { get; set; }
    public required string Text { get; set; }

    /// <summary>When the student ticked it (activities and practice questions only).</summary>
    public DateTimeOffset? DoneAt { get; set; }
}
