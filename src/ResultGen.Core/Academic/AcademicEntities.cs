using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Academic;

/// <summary>A school year, e.g. "2026/2027".</summary>
public sealed class AcademicSession : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Name { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsCurrent { get; set; }

    public List<Term> Terms { get; set; } = [];
}

public enum TermName
{
    First,
    Second,
    Third,
}

public sealed class Term : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid AcademicSessionId { get; set; }
    public TermName Name { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsCurrent { get; set; }

    public AcademicSession? AcademicSession { get; set; }
}

/// <summary>A class (arm), e.g. Name "JSS 2A", Level "JSS 2".</summary>
public sealed class SchoolClass : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Name { get; set; }
    public required string Level { get; set; }
}

public sealed class Subject : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Name { get; set; }

    /// <summary>Short unique code within the school, e.g. "MTH".</summary>
    public required string Code { get; set; }
}

/// <summary>A teacher teaches a subject to a class in a session. A teacher is a user with the Teacher role.</summary>
public sealed class TeacherAssignment : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TeacherUserId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid AcademicSessionId { get; set; }

    public AppUser? Teacher { get; set; }
    public SchoolClass? SchoolClass { get; set; }
    public Subject? Subject { get; set; }
    public AcademicSession? AcademicSession { get; set; }
}
