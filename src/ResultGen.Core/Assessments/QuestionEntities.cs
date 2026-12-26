using ResultGen.Core.Common;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

/// <summary>One question of an assessment that is marked question by question (ADR-0017). The question maxima add up to
/// the assessment's MaxScore.</summary>
public sealed class AssessmentQuestion : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid AssessmentId { get; set; }
    public int Number { get; set; }
    public decimal MaxMark { get; set; }
    public string? Text { get; set; }

    public Assessment? Assessment { get; set; }
    public QuestionTopicMapping? Mapping { get; set; }
}

public enum MappingSource
{
    /// <summary>A person chose the topic.</summary>
    Manual,

    /// <summary>A person accepted the Assessment Intelligence agent's suggestion.</summary>
    AcceptedSuggestion,
}

/// <summary>The topic a question tests. At most one per question; no row means "not mapped yet".</summary>
public sealed class QuestionTopicMapping : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid QuestionId { get; set; }
    public Guid TopicId { get; set; }
    public MappingSource Source { get; set; }

    public Topic? Topic { get; set; }
}

/// <summary>One student's mark for one question. No row means no mark (absent or not entered); 0 is a real mark.</summary>
public sealed class StudentAnswer : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid QuestionId { get; set; }
    public Guid StudentId { get; set; }
    public decimal Mark { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedByUserId { get; set; }

    public AssessmentQuestion? Question { get; set; }
    public Student? Student { get; set; }
}
