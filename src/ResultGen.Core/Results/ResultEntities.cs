using ResultGen.Core.Academic;
using ResultGen.Core.Common;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Results;

public enum GradingSchemeType
{
    /// <summary>The school's own term grading (A to F by default). WAEC-style schemes come later.</summary>
    SchoolTerm,
}

public sealed class GradingScheme : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Name { get; set; }
    public GradingSchemeType Type { get; set; }
    public bool IsDefault { get; set; }

    public List<GradeBand> Bands { get; set; } = [];
}

/// <summary>A total of MinScore or more earns this grade, up to the next band's MinScore (rule R2).</summary>
public sealed class GradeBand : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid GradingSchemeId { get; set; }
    public decimal MinScore { get; set; }
    public required string Grade { get; set; }
    public required string Remark { get; set; }
}

public enum ResultSheetStatus
{
    Draft,
    Published,
}

/// <summary>The results of one class for one term. While Draft, results are calculated live; publishing
/// writes snapshot rows that never change until an admin unpublishes (rule R7, ADR-0007).</summary>
public sealed class ResultSheet : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }
    public ResultSheetStatus Status { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public Guid? PublishedByUserId { get; set; }
    public Guid? GradingSchemeId { get; set; }

    /// <summary>Snapshot (jsonb): the components and grade bands used when publishing.</summary>
    public string? ComponentsJson { get; set; }

    public string? GradingKeyJson { get; set; }

    /// <summary>Snapshot (jsonb): the subjects on the broadsheet, in order.</summary>
    public string? SubjectsJson { get; set; }

    public int RankedCount { get; set; }

    public Term? Term { get; set; }
    public SchoolClass? SchoolClass { get; set; }
}

/// <summary>Snapshot of one student's result in one subject, written at publish time.</summary>
public sealed class StudentSubjectResult : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid ResultSheetId { get; set; }
    public Guid StudentId { get; set; }
    public Guid SubjectId { get; set; }

    /// <summary>jsonb array of component scores, aligned with ResultSheet.ComponentsJson (null = missing).</summary>
    public required string ComponentScoresJson { get; set; }

    public decimal? Total { get; set; }
    public string? Grade { get; set; }
    public string? Remark { get; set; }
    public bool IsIncomplete { get; set; }
    public int? Position { get; set; }
    public int RankedCount { get; set; }

    public Student? Student { get; set; }
}

/// <summary>Snapshot of one student's overall term result, written at publish time.</summary>
public sealed class StudentTermSummary : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid ResultSheetId { get; set; }
    public Guid StudentId { get; set; }
    public int SubjectsCompleted { get; set; }
    public int SubjectsIncomplete { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal? Average { get; set; }
    public int? Position { get; set; }

    public Student? Student { get; set; }
}
