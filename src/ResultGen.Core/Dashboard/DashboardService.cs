using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Dashboard;

public sealed record PeriodDto(Guid Id, string Name, DateOnly? StartDate, DateOnly? EndDate);

public sealed record DashboardCountsDto(
    int Students, int Classes, int Subjects, int? Teachers, int? Parents, int? TeacherAssignments);

public sealed record ClassCountDto(Guid SchoolClassId, string ClassName, int Students);

public sealed record SubjectCountDto(Guid SubjectId, string SubjectName, int Assignments);

public sealed record RecentStudentDto(Guid Id, string FirstName, string LastName, string AdmissionNumber, string? ClassName);

/// <summary>Admin-only readiness of the school setup. Percentages are 0-100.</summary>
public sealed record SetupChecklistDto(
    bool HasCurrentSession,
    int TermsInCurrentSession,
    int Classes,
    int Subjects,
    int StudentsEnrolledPercent,
    int AssignmentCoveragePercent,
    int ParentLinkPercent);

public sealed record DashboardSummaryDto(
    PeriodDto? CurrentSession,
    PeriodDto? CurrentTerm,
    TermProgressDto? TermProgress,
    DashboardCountsDto Counts,
    IReadOnlyList<ClassCountDto> StudentsPerClass,
    IReadOnlyList<SubjectCountDto> AssignmentsPerSubject,
    IReadOnlyList<RecentStudentDto> RecentStudents,
    SetupChecklistDto? Setup);

/// <summary>
/// Real counts for the dashboard, always inside the current school (query filters) and, for students,
/// inside the caller's scope: admin = school, teacher = assigned classes, parent = own children.
/// </summary>
public sealed class DashboardService(IResultGenDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsView); // every school role has it; non-members get 403
        var isAdmin = tenant.Role == SchoolRole.SchoolAdmin;
        var isTeacher = tenant.Role == SchoolRole.Teacher;
        var userId = tenant.RequireUserId();

        var session = await db.AcademicSessions.AsNoTracking()
            .Where(s => s.IsCurrent)
            .Select(s => new PeriodDto(s.Id, s.Name, s.StartDate, s.EndDate))
            .FirstOrDefaultAsync(ct);
        var term = await db.Terms.AsNoTracking()
            .Where(t => t.IsCurrent)
            .Select(t => new { t.Id, t.Name, t.StartDate, t.EndDate, SessionName = t.AcademicSession!.Name })
            .FirstOrDefaultAsync(ct);
        var currentTerm = term is null ? null : new PeriodDto(term.Id, $"{term.Name} term", term.StartDate, term.EndDate);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        var students = db.VisibleStudents(tenant).AsNoTracking();
        var sessionId = session?.Id;

        var assignments = db.TeacherAssignments.AsNoTracking().Where(a => a.AcademicSessionId == sessionId);
        if (isTeacher) assignments = assignments.Where(a => a.TeacherUserId == userId);
        var showAssignments = isAdmin || isTeacher;

        var counts = new DashboardCountsDto(
            Students: await students.CountAsync(ct),
            Classes: await db.SchoolClasses.CountAsync(ct),
            Subjects: await db.Subjects.CountAsync(ct),
            Teachers: isAdmin ? await db.SchoolMemberships.CountAsync(m => m.Role == SchoolRole.Teacher, ct) : null,
            Parents: isAdmin ? await db.SchoolMemberships.CountAsync(m => m.Role == SchoolRole.Parent, ct) : null,
            TeacherAssignments: showAssignments ? await assignments.CountAsync(ct) : null);

        var perClass = await db.SchoolClasses.AsNoTracking()
            .OrderBy(c => c.Level).ThenBy(c => c.Name)
            .Select(c => new ClassCountDto(
                c.Id,
                c.Name,
                students.Count(s => s.Enrollments.Any(e => e.SchoolClassId == c.Id && e.AcademicSessionId == sessionId))))
            .ToListAsync(ct);
        if (!isAdmin) perClass = perClass.Where(c => c.Students > 0).ToList();

        IReadOnlyList<SubjectCountDto> perSubject = showAssignments
            ? await db.Subjects.AsNoTracking()
                .OrderBy(s => s.Name)
                .Select(s => new SubjectCountDto(s.Id, s.Name, assignments.Count(a => a.SubjectId == s.Id)))
                .ToListAsync(ct)
            : [];

        var recent = await students
            .OrderByDescending(s => s.Id) // version 7 GUIDs are time-ordered: newest first
            .Take(5)
            .Select(s => new RecentStudentDto(
                s.Id, s.FirstName, s.LastName, s.AdmissionNumber,
                s.Enrollments.Where(e => e.AcademicSessionId == sessionId).Select(e => e.SchoolClass!.Name).FirstOrDefault()))
            .ToListAsync(ct);

        var setup = isAdmin ? await GetSetupAsync(session, counts, ct) : null;

        return new DashboardSummaryDto(
            session,
            currentTerm,
            term is null ? null : DashboardMath.TermProgress(term.StartDate, term.EndDate, today),
            counts,
            perClass,
            perSubject,
            recent,
            setup);
    }

    private async Task<SetupChecklistDto> GetSetupAsync(PeriodDto? session, DashboardCountsDto counts, CancellationToken ct)
    {
        var sessionId = session?.Id;
        var totalStudents = counts.Students;

        var enrolled = await db.Students.CountAsync(s => s.Enrollments.Any(e => e.AcademicSessionId == sessionId), ct);
        var linked = await db.Students.CountAsync(s => db.ParentStudentLinks.Any(l => l.StudentId == s.Id), ct);
        var coveredPairs = await db.TeacherAssignments
            .Where(a => a.AcademicSessionId == sessionId)
            .Select(a => new { a.SchoolClassId, a.SubjectId })
            .Distinct()
            .CountAsync(ct);
        var terms = sessionId is null ? 0 : await db.Terms.CountAsync(t => t.AcademicSessionId == sessionId, ct);

        return new SetupChecklistDto(
            HasCurrentSession: session is not null,
            TermsInCurrentSession: terms,
            Classes: counts.Classes,
            Subjects: counts.Subjects,
            StudentsEnrolledPercent: DashboardMath.Percent(enrolled, totalStudents),
            AssignmentCoveragePercent: DashboardMath.Percent(coveredPairs, counts.Classes * counts.Subjects),
            ParentLinkPercent: DashboardMath.Percent(linked, totalStudents));
    }
}
