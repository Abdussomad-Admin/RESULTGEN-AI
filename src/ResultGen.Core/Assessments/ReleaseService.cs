using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

public sealed record ReleasedPartDto(string Label, decimal MaxScore, decimal? Score);

/// <summary>One student's marks in one released assessment. No position, class average or other student.</summary>
public sealed record ReleasedResultDto(
    Guid AssessmentId, Guid StudentId, string StudentName, string ClassName, string SubjectName, string Title, string TermLabel, DateOnly? Date,
    DateTimeOffset ReleasedAt, decimal MaxScore, decimal? Total, decimal? Percent, IReadOnlyList<ReleasedPartDto> Parts);

/// <summary>
/// Releases one test before the term results are published (ADR-0019). A teacher can do this for their own class and subject,
/// an admin for any. Until then students and parents see nothing of it.
/// </summary>
public sealed class ReleaseService(
    IResultGenDbContext db, ITenantContext tenant, AssessmentService assessments, NotificationWriter notifications, TimeProvider clock)
{
    /// <summary>Safe to call again: a student who got a mark later is told, nobody is told twice.</summary>
    public async Task<AssessmentDetailDto> ReleaseAsync(Guid id, CancellationToken ct)
    {
        var assessment = await LoadAsync(id, ct);
        var students = await db.SectionScores.Where(s => s.Section!.AssessmentId == id).Select(s => s.StudentId).Distinct().ToListAsync(ct);
        if (students.Count == 0) throw new ConflictException("Enter or upload the scores first. There is nothing to release yet.");

        if (assessment.ReleasedAt is null)
        {
            assessment.ReleasedAt = clock.GetUtcNow();
            assessment.ReleasedByUserId = tenant.UserId;
            db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.released", nameof(Assessment), id, new { students = students.Count }));
        }

        var name = $"{assessment.Subject!.Name} {assessment.Title}";
        await notifications.AddForStudentsAsync(NotificationType.AssessmentReleased, id, students, (child, studentId) =>
            ($"{(child is null ? "Your" : $"{child}'s")} {name} result is out", "Open it to see the marks and the topics.", $"/released/{id}/{studentId}"), ct);
        await db.SaveChangesAsync(ct);
        return await assessments.GetAsync(id, ct);
    }

    /// <summary>Hides the marks again, for example to correct a mistake.</summary>
    public async Task<AssessmentDetailDto> TakeBackAsync(Guid id, CancellationToken ct)
    {
        var assessment = await LoadAsync(id, ct);
        if (assessment.ReleasedAt is null) throw new ConflictException("This assessment is not released.");
        assessment.ReleasedAt = null;
        assessment.ReleasedByUserId = null;
        await notifications.RemoveAsync(id, ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.release-withdrawn", nameof(Assessment), id));
        await db.SaveChangesAsync(ct);
        return await assessments.GetAsync(id, ct);
    }

    /// <summary>For a student: their own. For a parent: their linked children's. The newest first.</summary>
    public async Task<IReadOnlyList<ReleasedResultDto>> ListAsync(CancellationToken ct) => await ReadAsync(await StudentsInViewAsync(ct), null, ct);

    public async Task<ReleasedResultDto> GetAsync(Guid assessmentId, Guid studentId, CancellationToken ct)
    {
        var allowed = await StudentsInViewAsync(ct);
        var rows = allowed.Contains(studentId) ? await ReadAsync([studentId], assessmentId, ct) : [];
        return rows.SingleOrDefault() ?? throw new NotFoundException(nameof(Assessment), assessmentId);
    }

    private async Task<IReadOnlyList<ReleasedResultDto>> ReadAsync(List<Guid> studentIds, Guid? assessmentId, CancellationToken ct)
    {
        var released = await db.Assessments.AsNoTracking()
            .Where(a => a.ReleasedAt != null && (assessmentId == null || a.Id == assessmentId))
            .Where(a => db.SectionScores.Any(s => s.Section!.AssessmentId == a.Id && studentIds.Contains(s.StudentId)))
            .OrderByDescending(a => a.ReleasedAt).Take(50)
            .Select(a => new
            {
                a.Id, a.Title, a.Date, a.MaxScore, a.ReleasedAt, ClassName = a.SchoolClass!.Name, SubjectName = a.Subject!.Name,
                SessionName = a.Term!.AcademicSession!.Name, TermName = a.Term.Name,
            }).ToListAsync(ct);
        var ids = released.Select(a => a.Id).ToList();
        var sections = (await db.AssessmentSections.AsNoTracking().Where(s => ids.Contains(s.AssessmentId)).OrderBy(s => s.Order)
            .Select(s => new { s.Id, s.AssessmentId, s.MaxScore, Topic = s.Topic != null ? s.Topic.Name : null }).ToListAsync(ct)).ToLookup(s => s.AssessmentId);
        var scores = (await db.SectionScores.AsNoTracking().Where(s => ids.Contains(s.Section!.AssessmentId) && studentIds.Contains(s.StudentId))
            .Select(s => new { s.SectionId, s.StudentId, s.Score }).ToListAsync(ct)).ToDictionary(s => (s.SectionId, s.StudentId), s => s.Score);
        var names = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.FirstName + " " + s.LastName, ct);

        return released.SelectMany(a => studentIds.Select(student =>
        {
            var parts = sections[a.Id].Select(s => new ReleasedPartDto(s.Topic ?? "Other questions", s.MaxScore,
                scores.TryGetValue((s.Id, student), out var score) ? score : null)).ToList();
            if (parts.Count == 1 && parts[0].Label == "Other questions") parts = [parts[0] with { Label = "Score" }];
            // A missing part is never counted as 0, so there is no total then.
            decimal? total = parts.All(p => p.Score is not null) ? parts.Sum(p => p.Score!.Value) : null;
            return new ReleasedResultDto(a.Id, student, names[student], a.ClassName, a.SubjectName, a.Title, TermLabels.Full(a.SessionName, a.TermName), a.Date,
                a.ReleasedAt!.Value, a.MaxScore, total, total is { } t ? Math.Round(100 * t / a.MaxScore, 1) : null, parts);
        }).Where(r => r.Parts.Any(p => p.Score is not null))).ToList();
    }

    private async Task<List<Guid>> StudentsInViewAsync(CancellationToken ct)
    {
        var userId = tenant.RequireUserId();
        return tenant.Role switch
        {
            SchoolRole.Student => await db.Students.Where(s => s.UserId == userId).Select(s => s.Id).ToListAsync(ct),
            SchoolRole.Parent => await db.ParentStudentLinks.Where(l => l.ParentUserId == userId).Select(l => l.StudentId).Distinct().ToListAsync(ct),
            _ => throw new ForbiddenException("This page is for students and parents. Staff see the marks under Upload results."),
        };
    }

    private async Task<Assessment> LoadAsync(Guid id, CancellationToken ct)
    {
        var assessment = await db.Assessments.Include(a => a.Term).Include(a => a.Subject).FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException(nameof(Assessment), id);
        await db.EnsureAssignedAsync(tenant, Permissions.ScoresEnter, assessment.SchoolClassId, assessment.SubjectId, assessment.Term!.AcademicSessionId, ct);
        return assessment;
    }
}
