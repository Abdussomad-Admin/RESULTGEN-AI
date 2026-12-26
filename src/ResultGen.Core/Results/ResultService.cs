using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Results;

public sealed record ComponentHeader(string Code, string Name, decimal MaxScore);

public sealed record SubjectHeader(Guid Id, string Name, string Code);

public sealed record BroadsheetRow(
    Guid StudentId,
    string AdmissionNumber,
    string Name,
    IReadOnlyList<SubjectResult> Subjects,
    int SubjectsCompleted,
    int SubjectsIncomplete,
    decimal GrandTotal,
    decimal? Average,
    int? Position);

public sealed record BroadsheetDto(
    Guid TermId,
    string SessionName,
    string TermName,
    Guid SchoolClassId,
    string ClassName,
    ResultSheetStatus Status,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<ComponentHeader> Components,
    IReadOnlyList<SubjectHeader> Subjects,
    IReadOnlyList<GradeBandDto> GradingKey,
    int ClassSize,
    int RankedCount,
    IReadOnlyList<BroadsheetRow> Students);

public sealed record ResultSheetStatusDto(Guid SchoolClassId, string ClassName, ResultSheetStatus Status, DateTimeOffset? PublishedAt);

public sealed record ChildTermResultDto(
    Guid TermId, string SessionName, string TermName, Guid SchoolClassId, string ClassName,
    DateTimeOffset? PublishedAt, decimal? Average, int? Position, int RankedCount);

public sealed record ChildResultsDto(Guid StudentId, string AdmissionNumber, string Name, IReadOnlyList<ChildTermResultDto> Results);

public sealed class ResultService(IResultGenDbContext db, ITenantContext tenant, GradingService grading, NotificationWriter notifications, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Result status of every class the user can see, for one term.</summary>
    public async Task<IReadOnlyList<ResultSheetStatusDto>> ListSheetsAsync(Guid termId, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.ResultsView);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Parents see results under My children.");
        var term = await db.Terms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException(nameof(Term), termId);

        var classes = db.SchoolClasses.AsNoTracking();
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            classes = classes.Where(c => db.TeacherAssignments.Any(a =>
                a.TeacherUserId == userId && a.SchoolClassId == c.Id && a.AcademicSessionId == term.AcademicSessionId));
        }

        return await classes.OrderBy(c => c.Level).ThenBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Name,
                Sheet = db.ResultSheets.Where(r => r.TermId == termId && r.SchoolClassId == c.Id)
                    .Select(r => new { r.Status, r.PublishedAt }).FirstOrDefault(),
            })
            .Select(x => new ResultSheetStatusDto(
                x.Id, x.Name, x.Sheet == null ? ResultSheetStatus.Draft : x.Sheet.Status, x.Sheet == null ? null : x.Sheet.PublishedAt))
            .ToListAsync(ct);
    }

    /// <summary>Published: the frozen snapshot. Draft: calculated live from the current scores and bands.
    /// Parents get only published sheets, with only their own children's rows.</summary>
    public async Task<BroadsheetDto> GetBroadsheetAsync(Guid termId, Guid schoolClassId, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.ResultsView);
        var header = await HeaderAsync(termId, schoolClassId, ct);
        await EnsureClassAccessAsync(scope, header, ct);

        var sheet = await db.ResultSheets.AsNoTracking().FirstOrDefaultAsync(r => r.TermId == termId && r.SchoolClassId == schoolClassId, ct);
        var published = sheet?.Status == ResultSheetStatus.Published;
        if (scope == PermissionScope.Linked && !published) throw new NotFoundException(nameof(ResultSheet), schoolClassId);

        var broadsheet = published ? await FromSnapshotAsync(header, sheet!, ct) : FromLive(header, await CalculateAsync(header, ct));
        if (scope != PermissionScope.Linked) return broadsheet;

        var children = await LinkedChildrenAsync(ct);
        var rows = broadsheet.Students.Where(s => children.Contains(s.StudentId)).ToList();
        if (rows.Count == 0) throw new NotFoundException(nameof(ResultSheet), schoolClassId);
        return broadsheet with { Students = rows };
    }

    /// <summary>R7: freezes the live results (and the grading key used) as snapshot rows.</summary>
    public async Task<BroadsheetDto> PublishAsync(Guid termId, Guid schoolClassId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.ResultsPublish);
        var header = await HeaderAsync(termId, schoolClassId, ct);
        var sheet = await db.ResultSheets.FirstOrDefaultAsync(r => r.TermId == termId && r.SchoolClassId == schoolClassId, ct);
        if (sheet?.Status == ResultSheetStatus.Published) throw new ConflictException("These results are already published.");

        var (result, schemeId) = await CalculateAsync(header, ct);
        if (result.Students.Count == 0 || result.Subjects.Count == 0)
            throw new ConflictException("There are no students or no CA/Exam assessments for this class and term yet.");

        if (sheet is null)
        {
            sheet = new ResultSheet { TermId = termId, SchoolClassId = schoolClassId };
            db.ResultSheets.Add(sheet);
        }

        sheet.Status = ResultSheetStatus.Published;
        sheet.PublishedAt = clock.GetUtcNow();
        sheet.PublishedByUserId = tenant.UserId;
        sheet.GradingSchemeId = schemeId;
        sheet.RankedCount = result.RankedCount;
        sheet.ComponentsJson = JsonSerializer.Serialize(result.Components.Select(c => new ComponentHeader(c.Code, c.Name, c.MaxScore)), Json);
        sheet.SubjectsJson = JsonSerializer.Serialize(result.Subjects.Select(s => new SubjectHeader(s.Id, s.Name, s.Code)), Json);
        sheet.GradingKeyJson = JsonSerializer.Serialize(result.Bands.Select(b => new GradeBandDto(b.MinScore, b.Grade, b.Remark)), Json);

        foreach (var student in result.Students)
        {
            db.StudentTermSummaries.Add(new StudentTermSummary
            {
                ResultSheetId = sheet.Id,
                StudentId = student.Student.Id,
                SubjectsCompleted = student.SubjectsCompleted,
                SubjectsIncomplete = student.SubjectsIncomplete,
                GrandTotal = student.GrandTotal,
                Average = student.Average,
                Position = student.Position,
            });
            foreach (var subject in student.Subjects)
            {
                db.StudentSubjectResults.Add(new StudentSubjectResult
                {
                    ResultSheetId = sheet.Id,
                    StudentId = student.Student.Id,
                    SubjectId = subject.SubjectId,
                    ComponentScoresJson = JsonSerializer.Serialize(subject.ComponentScores, Json),
                    Total = subject.Total,
                    Grade = subject.Grade,
                    Remark = subject.Remark,
                    IsIncomplete = subject.IsIncomplete,
                    Position = subject.Position,
                    RankedCount = subject.RankedCount,
                });
            }
        }

        db.AuditLogs.Add(AuditLog.Create(tenant, "results.published", nameof(ResultSheet), sheet.Id,
            new { termId, schoolClassId, students = result.Students.Count, ranked = result.RankedCount }));
        var term = TermLabels.Full(header.SessionName, header.TermName);
        await notifications.AddForStudentsAsync(NotificationType.TermResults, sheet.Id, result.Students.Select(s => s.Student.Id).ToList(), (child, studentId) =>
            ($"{(child is null ? "Your" : $"{child}'s")} {term} results are out", "All subjects, with totals and grades.",
                child is null ? $"/?term={termId}" : $"/my-results?term={termId}&student={studentId}"), ct);
        await db.SaveChangesAsync(ct);
        return await GetBroadsheetAsync(termId, schoolClassId, ct);
    }

    /// <summary>Back to Draft: the snapshot is removed and results are calculated live again. Audited.</summary>
    public async Task<BroadsheetDto> UnpublishAsync(Guid termId, Guid schoolClassId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.ResultsPublish);
        await HeaderAsync(termId, schoolClassId, ct);
        var sheet = await db.ResultSheets.FirstOrDefaultAsync(r => r.TermId == termId && r.SchoolClassId == schoolClassId, ct);
        if (sheet?.Status != ResultSheetStatus.Published) throw new ConflictException("These results are not published.");

        db.StudentSubjectResults.RemoveRange(await db.StudentSubjectResults.Where(r => r.ResultSheetId == sheet.Id).ToListAsync(ct));
        db.StudentTermSummaries.RemoveRange(await db.StudentTermSummaries.Where(r => r.ResultSheetId == sheet.Id).ToListAsync(ct));
        sheet.Status = ResultSheetStatus.Draft;
        sheet.PublishedAt = null;
        sheet.PublishedByUserId = null;
        sheet.ComponentsJson = sheet.SubjectsJson = sheet.GradingKeyJson = null;
        sheet.RankedCount = 0;
        await notifications.RemoveAsync(sheet.Id, ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "results.unpublished", nameof(ResultSheet), sheet.Id, new { termId, schoolClassId }));
        await db.SaveChangesAsync(ct);
        return await GetBroadsheetAsync(termId, schoolClassId, ct);
    }

    /// <summary>For parents: each linked child with their published term results.</summary>
    public async Task<IReadOnlyList<ChildResultsDto>> MyChildrenAsync(CancellationToken ct)
    {
        if (tenant.RequireScope(Permissions.ResultsView) != PermissionScope.Linked)
            throw new ForbiddenException("This list is for parents.");
        var children = await LinkedChildrenAsync(ct);

        var students = await db.Students.AsNoTracking().Where(s => children.Contains(s.Id))
            .OrderBy(s => s.FirstName).Select(s => new { s.Id, s.AdmissionNumber, Name = s.FirstName + " " + s.LastName })
            .ToListAsync(ct);
        var results = await db.StudentTermSummaries.AsNoTracking()
            .Where(r => children.Contains(r.StudentId))
            .Join(db.ResultSheets.Where(s => s.Status == ResultSheetStatus.Published), r => r.ResultSheetId, s => s.Id, (r, s) => new
            {
                r.StudentId, s.TermId, SessionName = s.Term!.AcademicSession!.Name, TermName = s.Term.Name,
                s.SchoolClassId, ClassName = s.SchoolClass!.Name, s.PublishedAt, r.Average, r.Position, s.RankedCount,
                SessionStart = s.Term.AcademicSession.StartDate,
            })
            .ToListAsync(ct);

        return students.Select(s => new ChildResultsDto(s.Id, s.AdmissionNumber, s.Name, results
            .Where(r => r.StudentId == s.Id)
            .OrderByDescending(r => r.SessionStart).ThenByDescending(r => r.TermName)
            .Select(r => new ChildTermResultDto(r.TermId, r.SessionName, TermLabels.Short(r.TermName), r.SchoolClassId, r.ClassName,
                r.PublishedAt, r.Average, r.Position, r.RankedCount))
            .ToList())).ToList();
    }

    internal sealed record SheetHeader(Guid TermId, Guid AcademicSessionId, string SessionName, TermName TermName, Guid SchoolClassId, string ClassName);

    internal async Task<SheetHeader> HeaderAsync(Guid termId, Guid schoolClassId, CancellationToken ct)
    {
        var term = await db.Terms.AsNoTracking().Where(t => t.Id == termId)
            .Select(t => new { t.Id, t.AcademicSessionId, SessionName = t.AcademicSession!.Name, t.Name })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Term), termId);
        var className = await db.SchoolClasses.AsNoTracking().Where(c => c.Id == schoolClassId).Select(c => c.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(SchoolClass), schoolClassId);
        return new SheetHeader(term.Id, term.AcademicSessionId, term.SessionName, term.Name, schoolClassId, className);
    }

    internal async Task EnsureClassAccessAsync(PermissionScope scope, SheetHeader header, CancellationToken ct)
    {
        if (scope != PermissionScope.Assigned) return;
        var userId = tenant.RequireUserId();
        var assigned = await db.TeacherAssignments.AnyAsync(a =>
            a.TeacherUserId == userId && a.SchoolClassId == header.SchoolClassId && a.AcademicSessionId == header.AcademicSessionId, ct);
        if (!assigned) throw new ForbiddenException("You do not teach this class.");
    }

    internal async Task<HashSet<Guid>> LinkedChildrenAsync(CancellationToken ct)
    {
        var userId = tenant.RequireUserId();
        return (await db.ParentStudentLinks.Where(l => l.ParentUserId == userId).Select(l => l.StudentId).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Gathers the inputs from the database and runs the pure calculator.</summary>
    internal async Task<(ClassResult Result, Guid? SchemeId)> CalculateAsync(SheetHeader header, CancellationToken ct)
    {
        var components = await db.AssessmentComponents.AsNoTracking().OrderBy(c => c.Order)
            .Select(c => new CalcComponent(c.Id, c.Code, c.Name, c.MaxScore)).ToListAsync(ct);

        // Only term components count; diagnostic assessments never do.
        var assessments = await db.Assessments.AsNoTracking()
            .Where(a => a.TermId == header.TermId && a.SchoolClassId == header.SchoolClassId &&
                        a.Kind == AssessmentKind.TermComponent && a.ComponentId != null)
            .Select(a => new { a.Id, a.SubjectId, ComponentId = a.ComponentId!.Value, SubjectName = a.Subject!.Name, SubjectCode = a.Subject.Code })
            .ToListAsync(ct);
        var assessmentIds = assessments.Select(a => a.Id).ToList();
        var sections = await db.AssessmentSections.AsNoTracking().Where(s => assessmentIds.Contains(s.AssessmentId))
            .Select(s => new { s.Id, s.AssessmentId }).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToList();
        var scores = await db.SectionScores.AsNoTracking().Where(s => sectionIds.Contains(s.SectionId))
            .Select(s => new { s.SectionId, s.StudentId, s.Score }).ToListAsync(ct);

        var students = await db.Enrollments.AsNoTracking()
            .Where(e => e.SchoolClassId == header.SchoolClassId && e.AcademicSessionId == header.AcademicSessionId)
            .OrderBy(e => e.Student!.LastName).ThenBy(e => e.Student!.FirstName)
            .Select(e => new CalcStudent(e.StudentId, e.Student!.AdmissionNumber, e.Student.LastName + " " + e.Student.FirstName))
            .ToListAsync(ct);

        var subjects = assessments
            .GroupBy(a => a.SubjectId)
            .Select(g => new CalcSubject(g.Key, g.First().SubjectName, g.First().SubjectCode))
            .OrderBy(s => s.Name)
            .ToList();

        var scoreLookup = scores.ToDictionary(s => (s.SectionId, s.StudentId), s => (decimal?)s.Score);
        var calcScores = new List<CalcScore>();
        foreach (var assessment in assessments)
        {
            var assessmentSections = sections.Where(s => s.AssessmentId == assessment.Id).Select(s => s.Id).ToList();
            foreach (var student in students)
            {
                var sectionScores = assessmentSections.Select(id => scoreLookup.GetValueOrDefault((id, student.Id))).ToList();
                calcScores.Add(new CalcScore(student.Id, assessment.SubjectId, assessment.ComponentId, ResultCalculator.ComponentScore(sectionScores)));
            }
        }

        var (scheme, bands) = await grading.DefaultBandsAsync(ct);
        var result = ResultCalculator.Calculate(new ClassResultInput(components, subjects, students, bands, calcScores));
        return (result, scheme?.Id);
    }

    private static BroadsheetDto FromLive(SheetHeader h, (ClassResult Result, Guid? SchemeId) live)
    {
        var r = live.Result;
        return new BroadsheetDto(
            h.TermId, h.SessionName, TermLabels.Short(h.TermName), h.SchoolClassId, h.ClassName, ResultSheetStatus.Draft, null,
            r.Components.Select(c => new ComponentHeader(c.Code, c.Name, c.MaxScore)).ToList(),
            r.Subjects.Select(s => new SubjectHeader(s.Id, s.Name, s.Code)).ToList(),
            r.Bands.Select(b => new GradeBandDto(b.MinScore, b.Grade, b.Remark)).ToList(),
            r.Students.Count,
            r.RankedCount,
            Order(r.Students.Select(s => new BroadsheetRow(
                s.Student.Id, s.Student.AdmissionNumber, s.Student.Name, s.Subjects,
                s.SubjectsCompleted, s.SubjectsIncomplete, s.GrandTotal, s.Average, s.Position))));
    }

    private async Task<BroadsheetDto> FromSnapshotAsync(SheetHeader h, ResultSheet sheet, CancellationToken ct)
    {
        var subjects = JsonSerializer.Deserialize<List<SubjectHeader>>(sheet.SubjectsJson!, Json)!;
        var summaries = await db.StudentTermSummaries.AsNoTracking().Where(s => s.ResultSheetId == sheet.Id)
            .Select(s => new { s, s.Student!.AdmissionNumber, Name = s.Student.LastName + " " + s.Student.FirstName })
            .ToListAsync(ct);
        var subjectRows = (await db.StudentSubjectResults.AsNoTracking().Where(s => s.ResultSheetId == sheet.Id).ToListAsync(ct))
            .ToLookup(s => s.StudentId);

        var rows = summaries.Select(x =>
        {
            var byId = subjectRows[x.s.StudentId].ToDictionary(r => r.SubjectId);
            var cells = subjects.Where(subject => byId.ContainsKey(subject.Id)).Select(subject =>
            {
                var r = byId[subject.Id];
                return new SubjectResult(subject.Id, JsonSerializer.Deserialize<List<decimal?>>(r.ComponentScoresJson, Json)!,
                    r.Total, r.Grade, r.Remark, r.IsIncomplete, r.Position, r.RankedCount);
            }).ToList();
            return new BroadsheetRow(x.s.StudentId, x.AdmissionNumber, x.Name, cells,
                x.s.SubjectsCompleted, x.s.SubjectsIncomplete, x.s.GrandTotal, x.s.Average, x.s.Position);
        });

        return new BroadsheetDto(
            h.TermId, h.SessionName, TermLabels.Short(h.TermName), h.SchoolClassId, h.ClassName, ResultSheetStatus.Published, sheet.PublishedAt,
            JsonSerializer.Deserialize<List<ComponentHeader>>(sheet.ComponentsJson!, Json)!,
            subjects,
            JsonSerializer.Deserialize<List<GradeBandDto>>(sheet.GradingKeyJson!, Json)!,
            summaries.Count,
            sheet.RankedCount,
            Order(rows));
    }

    /// <summary>Best position first; unranked students last; then by name.</summary>
    private static List<BroadsheetRow> Order(IEnumerable<BroadsheetRow> rows) =>
        rows.OrderBy(r => r.Position ?? int.MaxValue).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
}
