using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Insights;

public sealed record TermProgressDto(string TermLabel, string ClassName, IReadOnlyList<ProgressPoint> Points);

public sealed record SubjectProgressDto(Guid SubjectId, string SubjectName, IReadOnlyList<TermProgressDto> Terms, IReadOnlyList<RepeatedWeakness> Repeated);

public sealed record StudentProgressDto(Guid StudentId, string FirstName, decimal Threshold, IReadOnlyList<SubjectProgressDto> Subjects);

/// <summary>One student's assessments over every term and session, with topics that stay weak. Admins see all subjects, teachers the
/// subjects they teach the student, parents and students only terms whose results are published. No rank and no class figures.</summary>
public sealed class StudentProgressService(IResultGenDbContext db, ITenantContext tenant, InsightsService insights)
{
    public async Task<StudentProgressDto> MineAsync(CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SelfView);
        var userId = tenant.RequireUserId();
        var me = await db.Students.Where(s => s.UserId == userId).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct)
            ?? throw new ForbiddenException("This account is not linked to a student record. Ask the school office.");
        return await LoadAsync(me, publishedOnly: true, taughtBy: null, ct);
    }

    public async Task<StudentProgressDto> StudentAsync(Guid studentId, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.ResultsView);
        if (!await db.VisibleStudents(tenant).AnyAsync(s => s.Id == studentId, ct)) throw new NotFoundException(nameof(Student), studentId);
        return await LoadAsync(studentId, scope == PermissionScope.Linked, scope == PermissionScope.Assigned ? tenant.RequireUserId() : null, ct);
    }

    private async Task<StudentProgressDto> LoadAsync(Guid studentId, bool publishedOnly, Guid? taughtBy, CancellationToken ct)
    {
        // The class of each session comes from the enrolment, so a promotion does not break the line.
        var parts = await (
            from e in db.Enrollments.AsNoTracking()
            join a in db.Assessments on e.SchoolClassId equals a.SchoolClassId
            where e.StudentId == studentId && a.Term!.AcademicSessionId == e.AcademicSessionId
                && (!publishedOnly || db.ResultSheets.Any(r => r.TermId == a.TermId && r.SchoolClassId == a.SchoolClassId && r.Status == ResultSheetStatus.Published))
                && (taughtBy == null || db.TeacherAssignments.Any(t => t.TeacherUserId == taughtBy && t.SchoolClassId == a.SchoolClassId
                    && t.SubjectId == a.SubjectId && t.AcademicSessionId == e.AcademicSessionId))
            select new
            {
                a.TermId, a.SchoolClassId, ClassName = a.SchoolClass!.Name, a.SubjectId, SubjectName = a.Subject!.Name,
                SessionId = e.AcademicSessionId, SessionName = a.Term!.AcademicSession!.Name, SessionStart = a.Term.AcademicSession.StartDate, TermName = a.Term.Name,
            }).Distinct().ToListAsync(ct);

        var subjects = new List<SubjectProgressDto>();
        foreach (var subject in parts.GroupBy(p => (p.SubjectId, p.SubjectName)).OrderBy(g => g.Key.SubjectName, StringComparer.Ordinal))
        {
            var terms = new List<TermProgressDto>();
            var inputs = new List<MasteryInput>();
            foreach (var p in subject.OrderBy(p => p.SessionStart).ThenBy(p => p.TermName))
            {
                var data = await insights.LoadAsync(new(p.TermId, p.SessionId, p.SessionName, p.TermName), p.SchoolClassId, p.SubjectId, ct, onlyStudent: studentId);
                inputs.Add(data.Input);
                var points = ProgressLine.For(data.Input, studentId);
                if (points.Count > 0) terms.Add(new(TermLabels.Full(p.SessionName, p.TermName), p.ClassName, points));
            }

            if (terms.Count > 0) subjects.Add(new(subject.Key.SubjectId, subject.Key.SubjectName, terms, RepeatedWeaknesses.For(inputs, studentId)));
        }

        var name = await db.Students.Where(s => s.Id == studentId).Select(s => s.FirstName).SingleAsync(ct);
        return new(studentId, name, await insights.ThresholdAsync(ct), subjects);
    }
}
