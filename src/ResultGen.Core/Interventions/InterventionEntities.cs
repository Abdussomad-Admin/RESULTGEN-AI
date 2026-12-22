using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Interventions;

public enum InterventionStatus
{
    Planned,
    Active,
    Completed,
}

/// <summary>Support for a group of students in one topic (FR-7.1), created from an approved AI recommendation
/// or by hand. Its outcome is measured by Diagnostic reassessments dated on or after StartDate (ADR-0012).</summary>
public sealed class Intervention : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid TopicId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public InterventionStatus Status { get; set; }

    /// <summary>The approved recommendation this came from, if any.</summary>
    public Guid? SourceRecommendationId { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public List<InterventionStudent> Students { get; set; } = [];
}

/// <summary>A student in an intervention, with the topic mastery frozen when the intervention was created, so
/// later scores can never move the baseline.</summary>
public sealed class InterventionStudent : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid InterventionId { get; set; }
    public Guid StudentId { get; set; }

    /// <summary>Topic mastery (%) at the start; null when the student had no scored section in the topic yet.</summary>
    public decimal? BaselinePercent { get; set; }

    /// <summary>How many assessments the baseline rests on.</summary>
    public int BaselineAssessmentCount { get; set; }
}
