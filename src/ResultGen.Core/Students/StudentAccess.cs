using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

/// <summary>
/// Applies the students.view scope on top of the school filter:
/// School = every student, Assigned = students enrolled in a class the teacher is assigned to in that
/// session, Linked = the parent's own children.
/// </summary>
public static class StudentAccess
{
    public static IQueryable<Student> VisibleStudents(this IResultGenDbContext db, ITenantContext tenant)
    {
        var scope = tenant.RequireScope(Permissions.StudentsView);
        var userId = tenant.RequireUserId();

        return scope switch
        {
            PermissionScope.School => db.Students,
            PermissionScope.Assigned => db.Students.Where(s =>
                db.Enrollments.Any(e => e.StudentId == s.Id &&
                    db.TeacherAssignments.Any(a => a.TeacherUserId == userId &&
                        a.SchoolClassId == e.SchoolClassId &&
                        a.AcademicSessionId == e.AcademicSessionId))),
            PermissionScope.Linked => db.Students.Where(s =>
                db.ParentStudentLinks.Any(l => l.ParentUserId == userId && l.StudentId == s.Id)),
            _ => throw new ForbiddenException("Unknown scope."),
        };
    }
}
