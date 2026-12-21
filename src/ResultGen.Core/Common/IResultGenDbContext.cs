using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Audit;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Common;

/// <summary>
/// What Core services need from the database. Core uses EF Core's provider-neutral API (DbSet, LINQ);
/// the PostgreSQL-specific setup lives only in Infrastructure (ADR-0002).
/// School-owned sets are filtered to the current school automatically (ADR-0003).
/// </summary>
public interface IResultGenDbContext
{
    DbSet<School> Schools { get; }
    DbSet<AppUser> Users { get; }
    DbSet<SchoolMembership> SchoolMemberships { get; }
    DbSet<AcademicSession> AcademicSessions { get; }
    DbSet<Term> Terms { get; }
    DbSet<SchoolClass> SchoolClasses { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<Student> Students { get; }
    DbSet<Enrollment> Enrollments { get; }
    DbSet<TeacherAssignment> TeacherAssignments { get; }
    DbSet<ParentStudentLink> ParentStudentLinks { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
