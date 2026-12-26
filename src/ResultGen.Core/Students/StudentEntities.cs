using ResultGen.Core.Academic;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public enum Gender
{
    Female,
    Male,
}

public sealed class Student : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string AdmissionNumber { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }

    /// <summary>Stand-in identity for AI prompts, e.g. "S-104" (FR-6.6). Never contains the name.</summary>
    public required string PseudonymCode { get; set; }

    /// <summary>The student's own login, if the school gave them one. Unique: one login belongs to one student.</summary>
    public Guid? UserId { get; set; }

    public List<Enrollment> Enrollments { get; set; } = [];
}

/// <summary>A student is in one class per session. Unique per (StudentId, AcademicSessionId).</summary>
public sealed class Enrollment : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid AcademicSessionId { get; set; }

    public Student? Student { get; set; }
    public SchoolClass? SchoolClass { get; set; }
    public AcademicSession? AcademicSession { get; set; }
}

public sealed class ParentStudentLink : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid ParentUserId { get; set; }
    public Guid StudentId { get; set; }

    public AppUser? Parent { get; set; }
    public Student? Student { get; set; }
}
