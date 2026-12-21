using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Results;

public sealed record ReportCardSubjectLine(
    string SubjectName,
    IReadOnlyList<decimal?> ComponentScores,
    decimal? Total,
    string? Grade,
    string? Remark,
    bool IsIncomplete,
    int? Position,
    int RankedCount);

/// <summary>Everything a report card shows, already calculated. The renderer only lays it out.</summary>
public sealed record ReportCardModel(
    string SchoolName,
    string StudentName,
    string AdmissionNumber,
    string ClassName,
    string SessionName,
    string TermName,
    bool IsDraft,
    IReadOnlyList<ComponentHeader> Components,
    IReadOnlyList<ReportCardSubjectLine> Subjects,
    decimal GrandTotal,
    decimal? Average,
    int? Position,
    int RankedCount,
    int ClassSize,
    IReadOnlyList<GradeBandDto> GradingKey,
    DateTimeOffset GeneratedAt);

/// <summary>Turns a report card into PDF bytes (QuestPDF in Infrastructure, ADR-0006).</summary>
public interface IReportCardRenderer
{
    byte[] Render(ReportCardModel model);
}

public sealed class ReportCardService(
    IResultGenDbContext db, ITenantContext tenant, ResultService results, IReportCardRenderer renderer, TimeProvider clock)
{
    /// <summary>
    /// Admins (school) and teachers (their classes) may download drafts, which are watermarked DRAFT.
    /// Parents may download only published report cards of their own children; anything else is 404.
    /// </summary>
    public async Task<(string FileName, byte[] Pdf)> RenderAsync(Guid termId, Guid studentId, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.ReportCardsDownload);
        if (scope == PermissionScope.Linked && !(await results.LinkedChildrenAsync(ct)).Contains(studentId))
            throw new NotFoundException(nameof(Student), studentId);

        var model = await BuildAsync(termId, studentId, scope, ct);
        var safeName = string.Concat(model.StudentName.Split(Path.GetInvalidFileNameChars()));
        var fileName = $"Report card - {safeName} - {model.SessionName.Replace('/', '-')} {model.TermName}{(model.IsDraft ? " - DRAFT" : string.Empty)}.pdf";
        return (fileName, renderer.Render(model));
    }

    public async Task<ReportCardModel> BuildAsync(Guid termId, Guid studentId, PermissionScope scope, CancellationToken ct)
    {
        var term = await db.Terms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct)
            ?? throw new NotFoundException("Term", termId);
        var classId = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.AcademicSessionId == term.AcademicSessionId)
            .Select(e => (Guid?)e.SchoolClassId).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Student), studentId);

        var header = await results.HeaderAsync(termId, classId, ct);
        await results.EnsureClassAccessAsync(scope, header, ct);

        // Parents only ever reach the published snapshot: a draft gives 404 inside GetBroadsheetAsync.
        var sheet = await results.GetBroadsheetAsync(termId, classId, ct);
        var row = sheet.Students.FirstOrDefault(s => s.StudentId == studentId)
            ?? throw new NotFoundException(nameof(Student), studentId);
        var schoolName = await db.Schools.AsNoTracking().Where(s => s.Id == tenant.SchoolId).Select(s => s.Name).FirstAsync(ct);
        var subjectNames = sheet.Subjects.ToDictionary(s => s.Id, s => s.Name);

        return new ReportCardModel(
            schoolName,
            row.Name,
            row.AdmissionNumber,
            sheet.ClassName,
            sheet.SessionName,
            sheet.TermName,
            sheet.Status == ResultSheetStatus.Draft,
            sheet.Components,
            row.Subjects.Select(s => new ReportCardSubjectLine(
                subjectNames[s.SubjectId], s.ComponentScores, s.Total, s.Grade, s.Remark, s.IsIncomplete, s.Position, s.RankedCount)).ToList(),
            row.GrandTotal,
            row.Average,
            row.Position,
            sheet.RankedCount,
            sheet.ClassSize,
            sheet.GradingKey,
            clock.GetUtcNow());
    }
}
