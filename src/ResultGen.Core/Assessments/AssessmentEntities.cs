using ResultGen.Core.Academic;
using ResultGen.Core.Common;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

/// <summary>A topic of a subject, e.g. Mathematics: Algebra. Assessment sections point at topics, so the
/// same scores feed both results and topic mastery (Day 3 plan, section 2).</summary>
public sealed class Topic : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid SubjectId { get; set; }
    public required string Name { get; set; }
    public int Order { get; set; }

    public Subject? Subject { get; set; }
}

/// <summary>A part of every subject's term result, e.g. CA /40 and Exam /60. A school's components add up to 100.</summary>
public sealed class AssessmentComponent : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public decimal MaxScore { get; set; }
    public int Order { get; set; }
}

public enum AssessmentKind
{
    /// <summary>Counts toward the term result as one component (CA or Exam) of a subject.</summary>
    TermComponent,

    /// <summary>A check-up or reassessment. Never counts toward term results.</summary>
    Diagnostic,
}

public enum AssessmentStatus
{
    Open,
    Locked,
}

public sealed class Assessment : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid SubjectId { get; set; }

    /// <summary>Required for TermComponent assessments, empty for Diagnostic ones.</summary>
    public Guid? ComponentId { get; set; }

    public AssessmentKind Kind { get; set; }
    public required string Title { get; set; }
    public DateOnly? Date { get; set; }
    public decimal MaxScore { get; set; }
    public AssessmentStatus Status { get; set; }

    /// <summary>When set, the students in it and their parents can see their own marks (ADR-0019).</summary>
    public DateTimeOffset? ReleasedAt { get; set; }
    public Guid? ReleasedByUserId { get; set; }

    public Term? Term { get; set; }
    public SchoolClass? SchoolClass { get; set; }
    public Subject? Subject { get; set; }
    public AssessmentComponent? Component { get; set; }
    public List<AssessmentSection> Sections { get; set; } = [];
}

/// <summary>A part of an assessment, usually tied to one topic, e.g. "Algebra /20". Section maxima add up to
/// the assessment's MaxScore. SchoolId is repeated here so the school filter applies to sections directly.</summary>
public sealed class AssessmentSection : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid AssessmentId { get; set; }
    public Guid? TopicId { get; set; }
    public decimal MaxScore { get; set; }
    public int Order { get; set; }

    public Assessment? Assessment { get; set; }
    public Topic? Topic { get; set; }
}

/// <summary>One student's score in one section. No row means no score (absent or not entered yet);
/// a score of 0 is a real score.</summary>
public sealed class SectionScore : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid SectionId { get; set; }
    public Guid StudentId { get; set; }
    public decimal Score { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedByUserId { get; set; }

    public AssessmentSection? Section { get; set; }
    public Student? Student { get; set; }
}
