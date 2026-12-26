using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

public sealed record SectionInput(Guid? TopicId, decimal MaxScore);

public sealed record SectionDto(Guid Id, Guid? TopicId, string Label, decimal MaxScore, int Order, string? TopicName = null);

public sealed record AssessmentSummaryDto(
    Guid Id,
    Guid TermId,
    string TermName,
    Guid SchoolClassId,
    string ClassName,
    Guid SubjectId,
    string SubjectName,
    Guid? ComponentId,
    string? ComponentCode,
    AssessmentKind Kind,
    string Title,
    DateOnly? Date,
    decimal MaxScore,
    AssessmentStatus Status,
    int SectionCount,
    int ScoreCount,
    int QuestionCount,
    DateTimeOffset? ReleasedAt,
    bool IsReadOnly);

public sealed record AssessmentDetailDto(AssessmentSummaryDto Assessment, IReadOnlyList<SectionDto> Sections);

public sealed record CreateAssessmentRequest(
    Guid TermId,
    Guid SchoolClassId,
    Guid SubjectId,
    AssessmentKind Kind,
    Guid? ComponentId,
    string Title,
    DateOnly? Date,
    decimal MaxScore,
    IReadOnlyList<SectionInput> Sections);

public sealed record UpdateAssessmentRequest(string Title, DateOnly? Date, IReadOnlyList<SectionInput> Sections);

public sealed class CreateAssessmentRequestValidator : AbstractValidator<CreateAssessmentRequest>
{
    public CreateAssessmentRequestValidator()
    {
        RuleFor(x => x.TermId).NotEmpty();
        RuleFor(x => x.SchoolClassId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.ComponentId).NotEmpty().When(x => x.Kind == AssessmentKind.TermComponent)
            .WithMessage("Choose the component (for example CA or Exam) this assessment counts as.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MaxScore).InclusiveBetween(1, 100).When(x => x.Kind == AssessmentKind.Diagnostic);
        RuleFor(x => x.Sections).NotNull();
    }
}

public sealed class UpdateAssessmentRequestValidator : AbstractValidator<UpdateAssessmentRequest>
{
    public UpdateAssessmentRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Sections).NotNull();
    }
}

/// <summary>Who may work on the scores of a class and subject: admins school-wide, teachers only where assigned.</summary>
public static class AssessmentAccess
{
    public static async Task EnsureAssignedAsync(
        this IResultGenDbContext db, ITenantContext tenant, string permission,
        Guid schoolClassId, Guid subjectId, Guid academicSessionId, CancellationToken ct)
    {
        var scope = tenant.RequireScope(permission);
        if (scope == PermissionScope.School) return;

        var userId = tenant.RequireUserId();
        var assigned = scope == PermissionScope.Assigned && await db.TeacherAssignments.AnyAsync(a =>
            a.TeacherUserId == userId && a.SchoolClassId == schoolClassId &&
            a.SubjectId == subjectId && a.AcademicSessionId == academicSessionId, ct);
        if (!assigned) throw new ForbiddenException("You are not assigned to teach this subject in this class.");
    }

    /// <summary>Marks of a term component are frozen while the class's results are published.</summary>
    internal static async Task<bool> IsPublishedAsync(this IResultGenDbContext db, Guid termId, Guid schoolClassId, AssessmentKind kind, CancellationToken ct) =>
        kind == AssessmentKind.TermComponent && await db.ResultSheets.AnyAsync(r =>
            r.TermId == termId && r.SchoolClassId == schoolClassId && r.Status == ResultSheetStatus.Published, ct);

    /// <summary>Assessments the user may see: all for admins, only assigned class and subject pairs for teachers.</summary>
    public static IQueryable<Assessment> VisibleAssessments(this IResultGenDbContext db, ITenantContext tenant)
    {
        var scope = tenant.RequireScope(Permissions.ScoresEnter);
        if (scope == PermissionScope.School) return db.Assessments;

        var userId = tenant.RequireUserId();
        return db.Assessments.Where(a => db.TeacherAssignments.Any(t =>
            t.TeacherUserId == userId && t.SchoolClassId == a.SchoolClassId &&
            t.SubjectId == a.SubjectId && t.AcademicSessionId == a.Term!.AcademicSessionId));
    }
}

public sealed class AssessmentService(
    IResultGenDbContext db,
    ITenantContext tenant,
    IValidator<CreateAssessmentRequest> createValidator,
    IValidator<UpdateAssessmentRequest> updateValidator)
{
    public async Task<IReadOnlyList<AssessmentSummaryDto>> ListAsync(
        Guid? termId, Guid? schoolClassId, Guid? subjectId, CancellationToken ct)
    {
        var query = db.VisibleAssessments(tenant).AsNoTracking();
        if (termId is { } t) query = query.Where(a => a.TermId == t);
        if (schoolClassId is { } c) query = query.Where(a => a.SchoolClassId == c);
        if (subjectId is { } s) query = query.Where(a => a.SubjectId == s);

        var rows = await Summaries(query).ToListAsync(ct);
        return rows.Select(ToDto)
            .OrderBy(a => a.ClassName).ThenBy(a => a.SubjectName).ThenBy(a => a.Kind).ThenBy(a => a.ComponentCode).ThenBy(a => a.Title)
            .ToList();
    }

    public async Task<AssessmentDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await Summaries(db.VisibleAssessments(tenant).AsNoTracking().Where(a => a.Id == id)).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Assessment), id);
        return new AssessmentDetailDto(ToDto(row), await SectionsAsync(id, ct));
    }

    public async Task<AssessmentDetailDto> CreateAsync(CreateAssessmentRequest request, CancellationToken ct)
    {
        await createValidator.ValidateRequestAsync(request, ct);
        var term = await db.Terms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TermId, ct)
            ?? throw new NotFoundException(nameof(Term), request.TermId);
        if (!await db.SchoolClasses.AnyAsync(c => c.Id == request.SchoolClassId, ct))
            throw new NotFoundException(nameof(SchoolClass), request.SchoolClassId);
        if (!await db.Subjects.AnyAsync(s => s.Id == request.SubjectId, ct))
            throw new NotFoundException(nameof(Subject), request.SubjectId);
        await db.EnsureAssignedAsync(tenant, Permissions.ScoresEnter, request.SchoolClassId, request.SubjectId, term.AcademicSessionId, ct);

        var maxScore = request.MaxScore;
        Guid? componentId = null;
        if (request.Kind == AssessmentKind.TermComponent)
        {
            var component = await db.AssessmentComponents.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ComponentId, ct)
                ?? throw new NotFoundException(nameof(AssessmentComponent), request.ComponentId!.Value);
            var taken = await db.Assessments.AnyAsync(a =>
                a.Kind == AssessmentKind.TermComponent && a.TermId == request.TermId &&
                a.SchoolClassId == request.SchoolClassId && a.SubjectId == request.SubjectId && a.ComponentId == component.Id, ct);
            if (taken) throw new ConflictException($"This class already has a {component.Name} assessment for this subject and term.");

            // A term component is always marked out of the component's maximum (e.g. CA /40), so totals add up to 100.
            maxScore = component.MaxScore;
            componentId = component.Id;
        }

        await ValidateSectionsAsync(request.SubjectId, maxScore, request.Sections, ct);

        var assessment = new Assessment
        {
            TermId = request.TermId,
            SchoolClassId = request.SchoolClassId,
            SubjectId = request.SubjectId,
            ComponentId = componentId,
            Kind = request.Kind,
            Title = request.Title.Trim(),
            Date = request.Date,
            MaxScore = maxScore,
            Status = AssessmentStatus.Open,
        };
        db.Assessments.Add(assessment);
        AddSections(assessment.Id, request.Sections);
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.created", nameof(Assessment), assessment.Id, request));
        await db.SaveChangesAsync(ct);
        return await GetAsync(assessment.Id, ct);
    }

    /// <summary>Title and date can always change. Sections can change only while no scores exist, so a saved
    /// score never ends up in a section that was removed or resized.</summary>
    public async Task<AssessmentDetailDto> UpdateAsync(Guid id, UpdateAssessmentRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateRequestAsync(request, ct);
        var assessment = await LoadForWriteAsync(id, ct);

        var sections = await db.AssessmentSections.Where(s => s.AssessmentId == id).OrderBy(s => s.Order).ToListAsync(ct);
        var unchanged = sections.Count == request.Sections.Count && sections
            .Zip(request.Sections)
            .All(p => p.First.TopicId == p.Second.TopicId && p.First.MaxScore == p.Second.MaxScore);

        if (!unchanged)
        {
            if (await db.AssessmentQuestions.AnyAsync(q => q.AssessmentId == id, ct))
                throw new ConflictException("This assessment is marked by question, so its sections follow from the questions.");
            if (await db.SectionScores.AnyAsync(s => s.Section!.AssessmentId == id, ct))
                throw new ConflictException("Scores have been entered, so the sections can no longer change.");
            await ValidateSectionsAsync(assessment.SubjectId, assessment.MaxScore, request.Sections, ct);
            db.AssessmentSections.RemoveRange(sections);
            AddSections(id, request.Sections);
        }

        assessment.Title = request.Title.Trim();
        assessment.Date = request.Date;
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.updated", nameof(Assessment), id, request));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var assessment = await LoadForWriteAsync(id, ct);
        if (await db.SectionScores.AnyAsync(s => s.Section!.AssessmentId == id, ct) || await db.StudentAnswers.AnyAsync(a => a.Question!.AssessmentId == id, ct))
            throw new ConflictException("This assessment has scores, so it cannot be deleted.");

        db.AssessmentSections.RemoveRange(await db.AssessmentSections.Where(s => s.AssessmentId == id).ToListAsync(ct));
        db.Assessments.Remove(assessment);
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.deleted", nameof(Assessment), id));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Locking stops score changes. Teachers can lock their own assessments; only admins unlock.</summary>
    public async Task<AssessmentDetailDto> SetStatusAsync(Guid id, AssessmentStatus status, CancellationToken ct)
    {
        if (status == AssessmentStatus.Open) tenant.RequireScope(Permissions.SchoolManage);
        var assessment = await LoadForWriteAsync(id, ct, allowLocked: true);
        assessment.Status = status;
        db.AuditLogs.Add(AuditLog.Create(tenant, status == AssessmentStatus.Locked ? "assessment.locked" : "assessment.unlocked", nameof(Assessment), id));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    internal async Task<IReadOnlyList<SectionDto>> SectionsAsync(Guid assessmentId, CancellationToken ct)
    {
        var sections = await db.AssessmentSections.AsNoTracking()
            .Where(s => s.AssessmentId == assessmentId)
            .OrderBy(s => s.Order)
            .Select(s => new { s.Id, s.TopicId, TopicName = s.Topic != null ? s.Topic.Name : null, s.MaxScore, s.Order })
            .ToListAsync(ct);
        return sections.Select(s => new SectionDto(
            s.Id, s.TopicId, s.TopicName ?? (sections.Count == 1 ? "Score" : $"Part {s.Order + 1}"), s.MaxScore, s.Order)).ToList();
    }

    private async Task<Assessment> LoadForWriteAsync(Guid id, CancellationToken ct, bool allowLocked = false)
    {
        var assessment = await db.Assessments.Include(a => a.Term).FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException(nameof(Assessment), id);
        await db.EnsureAssignedAsync(tenant, Permissions.ScoresEnter, assessment.SchoolClassId, assessment.SubjectId, assessment.Term!.AcademicSessionId, ct);
        if (!allowLocked && assessment.Status == AssessmentStatus.Locked)
            throw new ConflictException("This assessment is locked. An admin must unlock it first.");
        return assessment;
    }

    private async Task ValidateSectionsAsync(Guid subjectId, decimal maxScore, IReadOnlyList<SectionInput> sections, CancellationToken ct)
    {
        var errors = GradingRules.ValidateSections(maxScore, sections.Select(s => (s.TopicId, s.MaxScore)).ToList()).ToList();
        var topicIds = sections.Where(s => s.TopicId is not null).Select(s => s.TopicId!.Value).Distinct().ToList();
        if (topicIds.Count > 0)
        {
            var found = await db.Topics.CountAsync(t => topicIds.Contains(t.Id) && t.SubjectId == subjectId, ct);
            if (found != topicIds.Count) errors.Add("Every topic must belong to this subject.");
        }

        if (errors.Count > 0) throw GradingService.Invalid("sections", errors);
    }

    private void AddSections(Guid assessmentId, IReadOnlyList<SectionInput> sections)
    {
        for (var order = 0; order < sections.Count; order++)
        {
            db.AssessmentSections.Add(new AssessmentSection
            {
                AssessmentId = assessmentId, TopicId = sections[order].TopicId, MaxScore = sections[order].MaxScore, Order = order,
            });
        }
    }

    private sealed record SummaryRow(
        Guid Id, Guid TermId, string SessionName, TermName TermName, Guid SchoolClassId, string ClassName,
        Guid SubjectId, string SubjectName, Guid? ComponentId, string? ComponentCode, AssessmentKind Kind,
        string Title, DateOnly? Date, decimal MaxScore, AssessmentStatus Status, int SectionCount, int ScoreCount, int QuestionCount, DateTimeOffset? ReleasedAt, bool IsReadOnly);

    private IQueryable<SummaryRow> Summaries(IQueryable<Assessment> query) =>
        query.Select(a => new SummaryRow(
            a.Id, a.TermId, a.Term!.AcademicSession!.Name, a.Term.Name, a.SchoolClassId, a.SchoolClass!.Name,
            a.SubjectId, a.Subject!.Name, a.ComponentId, a.Component != null ? a.Component.Code : null, a.Kind,
            a.Title, a.Date, a.MaxScore, a.Status,
            db.AssessmentSections.Count(s => s.AssessmentId == a.Id),
            db.SectionScores.Count(s => s.Section!.AssessmentId == a.Id),
            db.AssessmentQuestions.Count(q => q.AssessmentId == a.Id), a.ReleasedAt,
            // Locked, or it counts towards term results that are already published.
            a.Status == AssessmentStatus.Locked || (a.Kind == AssessmentKind.TermComponent && db.ResultSheets.Any(r =>
                r.TermId == a.TermId && r.SchoolClassId == a.SchoolClassId && r.Status == ResultSheetStatus.Published))));

    private static AssessmentSummaryDto ToDto(SummaryRow r) => new(
        r.Id, r.TermId, TermLabels.Full(r.SessionName, r.TermName), r.SchoolClassId, r.ClassName, r.SubjectId, r.SubjectName,
        r.ComponentId, r.ComponentCode, r.Kind, r.Title, r.Date, r.MaxScore, r.Status, r.SectionCount, r.ScoreCount, r.QuestionCount, r.ReleasedAt, r.IsReadOnly);
}

public static class TermLabels
{
    /// <summary>"First term".</summary>
    public static string Short(TermName name) => $"{name} term";

    /// <summary>"2026/2027 First term".</summary>
    public static string Full(string sessionName, TermName name) => $"{sessionName} {Short(name)}";
}
