using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

public sealed record GridStudentDto(Guid StudentId, string AdmissionNumber, string Name, IReadOnlyList<decimal?> Scores);

/// <param name="ByQuestion">True when marks are entered per question: the columns (Assessment.Sections) are then its questions.</param>
public sealed record ScoreGridDto(AssessmentDetailDto Assessment, IReadOnlyList<GridStudentDto> Students, bool ResultsPublished, bool ByQuestion);

/// <summary>Score null clears the cell (absent). SectionId is the column's id: a topic section, or a question when marks are per question.</summary>
public sealed record ScoreEntry(Guid StudentId, Guid SectionId, decimal? Score);

public sealed record SaveScoresRequest(IReadOnlyList<ScoreEntry> Scores);

public sealed record ImportResultDto(IReadOnlyList<string> SectionHeaders, CsvPreview Preview, bool Saved, int ScoresSaved, int ScoresCleared);

public sealed class ScoreService(IResultGenDbContext db, ITenantContext tenant, AssessmentService assessments, TimeProvider clock)
{
    public async Task<ScoreGridDto> GetGridAsync(Guid assessmentId, CancellationToken ct)
    {
        var context = await LoadAsync(assessmentId, Permissions.ScoresEnter, ct);
        var detail = await assessments.GetAsync(assessmentId, ct);
        var (columns, byQuestion) = await ColumnsAsync(assessmentId, ct);
        var sectionIds = columns.Select(s => s.Id).ToList();
        var scores = await MarksAsync(sectionIds, byQuestion, ct);

        var students = (await RosterAsync(context, ct))
            .Select(r => new GridStudentDto(r.StudentId, r.AdmissionNumber, r.Name,
                sectionIds.Select(id => scores.TryGetValue((r.StudentId, id), out var score) ? score : (decimal?)null).ToList()))
            .ToList();
        return new ScoreGridDto(detail with { Sections = columns }, students, await IsPublishedAsync(context, ct), byQuestion);
    }

    /// <summary>Saves a batch from the grid. Every entry is checked first; one bad entry saves nothing.</summary>
    public async Task<ScoreGridDto> SaveAsync(Guid assessmentId, SaveScoresRequest request, CancellationToken ct)
    {
        var context = await LoadAsync(assessmentId, Permissions.ScoresEnter, ct);
        await EnsureWritableAsync(context, ct);

        var (columns, byQuestion) = await ColumnsAsync(assessmentId, ct);
        var sections = columns.ToDictionary(s => s.Id);
        var roster = (await RosterAsync(context, ct)).Select(r => r.StudentId).ToHashSet();
        var entries = request.Scores ?? [];
        var failures = new List<ValidationFailure>();
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var property = $"scores[{i}]";
            if (!sections.TryGetValue(entry.SectionId, out var section))
                failures.Add(new ValidationFailure(property, "This column is not part of the assessment."));
            else if (!roster.Contains(entry.StudentId))
                failures.Add(new ValidationFailure(property, "This student is not in the class."));
            else if (entry.Score is { } score && GradingRules.ValidateScore(score, section.MaxScore) is { } message)
                failures.Add(new ValidationFailure(property, message));
        }

        if (entries.GroupBy(e => (e.StudentId, e.SectionId)).Any(g => g.Count() > 1))
            failures.Add(new ValidationFailure("scores", "The same cell appears more than once."));
        if (failures.Count > 0) throw new ValidationException(failures);

        var (saved, cleared) = await ApplyAsync(assessmentId, entries, byQuestion, ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "scores.saved", nameof(Assessment), assessmentId, new { saved, cleared }));
        await db.SaveChangesAsync(ct);
        return await GetGridAsync(assessmentId, ct);
    }

    /// <summary>The usual import right: this assessment's own teacher, or an admin.</summary>
    internal Task EnsureCanImportAsync(Guid assessmentId, CancellationToken ct) => LoadAsync(assessmentId, Permissions.ScoresImport, ct);

    /// <summary>The class list with any scores already saved, ready to fill in.</summary>
    public async Task<TemplateFile> TemplateAsync(Guid assessmentId, TemplateFormat format, CancellationToken ct)
    {
        var context = await LoadAsync(assessmentId, Permissions.ScoresImport, ct);
        var (sections, roster, _, byQuestion) = await ImportLookupsAsync(context, ct);
        var existing = await MarksAsync(sections.Select(s => s.SectionId).ToList(), byQuestion, ct);

        return Spreadsheet.Template($"{context.ClassName} {context.SubjectName} {context.Title}", format,
            [ScoreCsv.AdmissionColumn, ScoreCsv.NameColumn, .. sections.Select(s => s.Header)],
            roster.Select(IReadOnlyList<object?> (r) =>
                [r.AdmissionNumber, r.Name, .. sections.Select(s => existing.TryGetValue((r.StudentId, s.SectionId), out var score) ? (object?)score : null)]));
    }

    /// <summary>Checks a file and shows every row with its errors. Saves nothing.</summary>
    public async Task<ImportResultDto> PreviewAsync(Guid assessmentId, ImportFile file, CancellationToken ct)
    {
        var context = await LoadAsync(assessmentId, Permissions.ScoresImport, ct);
        var (sections, preview, _) = await ParseAsync(context, file, ct);
        return new ImportResultDto(sections.Select(s => s.Header).ToList(), preview, false, 0, 0);
    }

    /// <summary>
    /// Checks the same file again and, only if it has no errors at all, saves every row in one SaveChanges
    /// (one database transaction): all rows or none. Blank cells clear a saved score (blank = absent).
    /// Students not in the file keep their scores.
    /// </summary>
    public async Task<ImportResultDto> CommitAsync(Guid assessmentId, ImportFile file, CancellationToken ct)
    {
        var context = await LoadAsync(assessmentId, Permissions.ScoresImport, ct);
        await EnsureWritableAsync(context, ct);
        var (sections, preview, byQuestion) = await ParseAsync(context, file, ct);
        var headers = sections.Select(s => s.Header).ToList();
        if (!preview.IsValid) return new ImportResultDto(headers, preview, false, 0, 0);

        var entries = preview.Rows
            .SelectMany(row => sections.Select((section, i) => new ScoreEntry(row.StudentId!.Value, section.SectionId, row.Scores[i])))
            .ToList();
        var (saved, cleared) = await ApplyAsync(assessmentId, entries, byQuestion, ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "scores.imported", nameof(Assessment), assessmentId,
            new { rows = preview.Rows.Count, saved, cleared }));
        await db.SaveChangesAsync(ct);
        return new ImportResultDto(headers, preview, true, saved, cleared);
    }

    private async Task<(IReadOnlyList<CsvSection> Sections, CsvPreview Preview, bool ByQuestion)> ParseAsync(AssessmentContext context, ImportFile file, CancellationToken ct)
    {
        using var reader = Spreadsheet.Open(file);
        var (sections, roster, admissionNumbers, byQuestion) = await ImportLookupsAsync(context, ct);
        return (sections, ScoreCsv.Parse(reader, sections, roster, admissionNumbers), byQuestion);
    }

    private async Task<(IReadOnlyList<CsvSection>, IReadOnlyList<CsvRosterStudent>, IReadOnlySet<string>, bool ByQuestion)> ImportLookupsAsync(
        AssessmentContext context, CancellationToken ct)
    {
        var (columns, byQuestion) = await ColumnsAsync(context.Id, ct);
        var sections = columns
            .Select(s => new CsvSection(s.Id, ScoreCsv.SectionHeader(s.Label, s.MaxScore), s.MaxScore))
            .ToList();
        var roster = (await RosterAsync(context, ct)).Select(r => new CsvRosterStudent(r.StudentId, r.AdmissionNumber, r.Name)).ToList();
        var admissionNumbers = (await db.Students.AsNoTracking().Select(s => s.AdmissionNumber).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (sections, roster, admissionNumbers, byQuestion);
    }

    /// <summary>What marks are entered against: the questions when the assessment has them, else its topic sections.</summary>
    private async Task<(IReadOnlyList<SectionDto> Columns, bool ByQuestion)> ColumnsAsync(Guid assessmentId, CancellationToken ct)
    {
        var questions = await db.AssessmentQuestions.AsNoTracking().Where(q => q.AssessmentId == assessmentId).OrderBy(q => q.Number)
            .Select(q => new { q.Id, q.Number, q.MaxMark, TopicId = q.Mapping == null ? (Guid?)null : q.Mapping.TopicId, Topic = q.Mapping == null ? null : q.Mapping.Topic!.Name })
            .ToListAsync(ct);
        return questions.Count == 0
            ? (await assessments.SectionsAsync(assessmentId, ct), false)
            : (questions.Select(q => new SectionDto(q.Id, q.TopicId, $"Q{q.Number}", q.MaxMark, q.Number, q.Topic)).ToList(), true);
    }

    private async Task<Dictionary<(Guid StudentId, Guid ColumnId), decimal>> MarksAsync(IReadOnlyList<Guid> columnIds, bool byQuestion, CancellationToken ct) => byQuestion
        ? await db.StudentAnswers.AsNoTracking().Where(a => columnIds.Contains(a.QuestionId)).ToDictionaryAsync(a => (a.StudentId, a.QuestionId), a => a.Mark, ct)
        : await db.SectionScores.AsNoTracking().Where(s => columnIds.Contains(s.SectionId)).ToDictionaryAsync(s => (s.StudentId, s.SectionId), s => s.Score, ct);

    /// <summary>Question marks, and the section scores that follow from them. Does not save; the caller saves once.</summary>
    private async Task<(int Saved, int Cleared)> ApplyAnswersAsync(Guid assessmentId, IReadOnlyList<ScoreEntry> entries, CancellationToken ct)
    {
        var questions = await db.AssessmentQuestions.AsNoTracking().Include(q => q.Mapping).Where(q => q.AssessmentId == assessmentId).ToListAsync(ct);
        var questionIds = questions.Select(q => q.Id).ToList();
        var studentIds = entries.Select(e => e.StudentId).Distinct().ToList();
        var answers = await db.StudentAnswers.Where(a => questionIds.Contains(a.QuestionId) && studentIds.Contains(a.StudentId))
            .ToDictionaryAsync(a => (a.StudentId, a.QuestionId), ct);
        var marks = studentIds.ToDictionary(id => id, id => answers.Values.Where(a => a.StudentId == id).ToDictionary(a => a.QuestionId, a => a.Mark));
        var now = clock.GetUtcNow();
        int saved = 0, cleared = 0;
        foreach (var entry in entries)
        {
            answers.TryGetValue((entry.StudentId, entry.SectionId), out var row);
            if (entry.Score is not { } mark)
            {
                if (row is null) continue;
                db.StudentAnswers.Remove(row);
                marks[entry.StudentId].Remove(entry.SectionId);
                cleared++;
                continue;
            }

            if (row?.Mark == mark) continue;
            if (row is null)
            {
                db.StudentAnswers.Add(new StudentAnswer { QuestionId = entry.SectionId, StudentId = entry.StudentId, Mark = mark, UpdatedAt = now, UpdatedByUserId = tenant.UserId });
            }
            else
            {
                row.Mark = mark;
                row.UpdatedAt = now;
                row.UpdatedByUserId = tenant.UserId;
            }

            marks[entry.StudentId][entry.SectionId] = mark;
            saved++;
        }

        var byTopic = questions.ToLookup(q => q.Mapping?.TopicId, q => q.Id);
        var sections = await db.AssessmentSections.AsNoTracking().Where(s => s.AssessmentId == assessmentId).ToListAsync(ct);
        await QuestionRollup.SaveScoresAsync(db, sections.Select(s => (s, byTopic[s.TopicId].ToList())).ToList(), marks, tenant.UserId, now, ct);
        return (saved, cleared);
    }

    /// <summary>Adds, changes or removes score rows. Does not save; the caller saves once.</summary>
    private async Task<(int Saved, int Cleared)> ApplyAsync(Guid assessmentId, IReadOnlyList<ScoreEntry> entries, bool byQuestion, CancellationToken ct)
    {
        if (byQuestion) return await ApplyAnswersAsync(assessmentId, entries, ct);
        var sectionIds = entries.Select(e => e.SectionId).Distinct().ToList();
        var studentIds = entries.Select(e => e.StudentId).Distinct().ToList();
        var existing = await db.SectionScores
            .Where(s => sectionIds.Contains(s.SectionId) && studentIds.Contains(s.StudentId))
            .ToDictionaryAsync(s => (s.StudentId, s.SectionId), ct);
        var now = clock.GetUtcNow();
        int saved = 0, cleared = 0;

        foreach (var entry in entries)
        {
            existing.TryGetValue((entry.StudentId, entry.SectionId), out var row);
            if (entry.Score is null)
            {
                if (row is null) continue;
                db.SectionScores.Remove(row);
                cleared++;
            }
            else if (row is null)
            {
                db.SectionScores.Add(new SectionScore
                {
                    SectionId = entry.SectionId, StudentId = entry.StudentId, Score = entry.Score.Value,
                    UpdatedAt = now, UpdatedByUserId = tenant.UserId,
                });
                saved++;
            }
            else if (row.Score != entry.Score.Value)
            {
                row.Score = entry.Score.Value;
                row.UpdatedAt = now;
                row.UpdatedByUserId = tenant.UserId;
                saved++;
            }
        }

        return (saved, cleared);
    }

    internal sealed record AssessmentContext(
        Guid Id, Guid TermId, Guid AcademicSessionId, Guid SchoolClassId, Guid SubjectId, string ClassName,
        string SubjectName, string Title, AssessmentKind Kind, AssessmentStatus Status);

    internal sealed record RosterRow(Guid StudentId, string AdmissionNumber, string Name);

    private async Task<AssessmentContext> LoadAsync(Guid id, string permission, CancellationToken ct)
    {
        var context = await db.Assessments.AsNoTracking().Where(a => a.Id == id)
            .Select(a => new AssessmentContext(a.Id, a.TermId, a.Term!.AcademicSessionId, a.SchoolClassId, a.SubjectId,
                a.SchoolClass!.Name, a.Subject!.Name, a.Title, a.Kind, a.Status))
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Assessment), id);
        await db.EnsureAssignedAsync(tenant, permission, context.SchoolClassId, context.SubjectId, context.AcademicSessionId, ct);
        return context;
    }

    private async Task EnsureWritableAsync(AssessmentContext context, CancellationToken ct)
    {
        if (context.Status == AssessmentStatus.Locked)
            throw new ConflictException("This assessment is locked. An admin must unlock it first.");
        if (await IsPublishedAsync(context, ct))
            throw new ConflictException("Results for this class and term are published. An admin must unpublish them before scores change.");
    }

    private Task<bool> IsPublishedAsync(AssessmentContext context, CancellationToken ct) => db.IsPublishedAsync(context.TermId, context.SchoolClassId, context.Kind, ct);

    private async Task<IReadOnlyList<RosterRow>> RosterAsync(AssessmentContext context, CancellationToken ct) =>
        await db.Enrollments.AsNoTracking()
            .Where(e => e.SchoolClassId == context.SchoolClassId && e.AcademicSessionId == context.AcademicSessionId)
            .OrderBy(e => e.Student!.LastName).ThenBy(e => e.Student!.FirstName)
            .Select(e => new RosterRow(e.StudentId, e.Student!.AdmissionNumber, e.Student.LastName + " " + e.Student.FirstName))
            .ToListAsync(ct);
}
