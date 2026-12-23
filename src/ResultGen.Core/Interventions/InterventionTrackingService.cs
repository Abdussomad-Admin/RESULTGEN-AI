using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Interventions;

public sealed record InterventionSummaryDto(
    Guid Id, string Title, InterventionStatus Status, Guid TermId, string TermLabel, Guid SchoolClassId, string ClassName,
    Guid SubjectId, string SubjectName, Guid TopicId, string TopicName, DateOnly StartDate, DateOnly? EndDate,
    int StudentCount, int Reassessed, decimal? AverageChange, decimal? MedianChange, int Improved, int Same, int Declined,
    int NotYetReassessed, Guid? SourceRecommendationId);

public sealed record InterventionStudentDto(
    Guid StudentId, string Name, string AdmissionNumber, decimal? BaselinePercent, int BaselineAssessmentCount,
    decimal? LatestPercent, decimal? ChangePoints, int ReassessmentCount, OutcomeCategory Category);

public sealed record ReassessmentDto(Guid AssessmentId, string Title, DateOnly? Date, decimal TopicMaxScore, int StudentsScored);

public sealed record InterventionDto(
    InterventionSummaryDto Info, string? Description, string? CreatedBy, DateTimeOffset CreatedAt,
    IReadOnlyList<InterventionStudentDto> Students, IReadOnlyList<string> Caveats, IReadOnlyList<ReassessmentDto> Reassessments);

public sealed record CreateInterventionRequest(
    Guid TermId, Guid SchoolClassId, Guid SubjectId, Guid TopicId, string Title, string? Description,
    IReadOnlyList<Guid> StudentIds, DateOnly? StartDate, DateOnly? EndDate);

public sealed record RecordReassessmentRequest(string? Title, decimal MaxScore, DateOnly? Date);

public sealed record SetInterventionStatusRequest(InterventionStatus Status);

/// <summary>Optional body for "Create interventions": the start date (default: today, or the term's last day if
/// the term is already over). Only assessments dated before the start count toward the baseline.</summary>
public sealed record CreateFromRecommendationRequest(DateOnly? StartDate);

public sealed record DefaultStartDto(DateOnly StartDate, DateOnly? TermStart, DateOnly? TermEnd);

/// <summary>
/// Intervention tracking (FR-7.1 to FR-7.3). Creates interventions from an approved recommendation or by hand,
/// freezes each student's baseline topic mastery at the start, records Diagnostic reassessments, and reports the
/// measured change with its caveats (ADR-0012). Teachers manage their assigned classes and subjects; admins the
/// whole school; parents see only "active support" for their own children through ParentReportService.
/// </summary>
public sealed class InterventionTrackingService(
    IResultGenDbContext db,
    ITenantContext tenant,
    InsightsService insights,
    AssessmentService assessments,
    TimeProvider clock)
{
    public const int MaxTitle = 120;
    public const int MaxDescription = 2000;

    public async Task<IReadOnlyList<InterventionSummaryDto>> ListAsync(InterventionStatus? status, CancellationToken ct)
    {
        var rows = await Visible().Include(i => i.Students).AsNoTracking()
            .Where(i => status == null || i.Status == status)
            .OrderByDescending(i => i.StartDate).ThenBy(i => i.Title).Take(200).ToListAsync(ct);
        var (labels, _) = await LabelsAsync(rows, ct);
        var outcomes = await OutcomesAsync(rows, ct);
        return rows.Select(i => Summary(i, labels, outcomes[i.Id].Summary)).ToList();
    }

    public async Task<InterventionDto> GetAsync(Guid id, CancellationToken ct)
    {
        var intervention = await Visible().Include(i => i.Students).AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new NotFoundException(nameof(Intervention), id);
        var (labels, _) = await LabelsAsync([intervention], ct);
        var outcome = (await OutcomesAsync([intervention], ct))[id];
        var studentIds = intervention.Students.Select(s => s.StudentId).ToList();
        var names = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => new { Name = s.LastName + " " + s.FirstName, s.AdmissionNumber }, ct);
        var baselines = intervention.Students.ToDictionary(s => s.StudentId);

        var students = outcome.Students
            .Select(o => new InterventionStudentDto(o.StudentId, names.GetValueOrDefault(o.StudentId)?.Name ?? "", names.GetValueOrDefault(o.StudentId)?.AdmissionNumber ?? "",
                o.BaselinePercent, baselines[o.StudentId].BaselineAssessmentCount, o.LatestPercent, o.ChangePoints, o.ReassessmentCount, o.Category))
            .OrderBy(s => s.Name, StringComparer.Ordinal).ToList();

        var reassessments = await ReassessmentSections(intervention)
            .Select(s => new ReassessmentDto(s.AssessmentId, s.Assessment!.Title, s.Assessment.Date, s.MaxScore,
                db.SectionScores.Count(sc => sc.SectionId == s.Id && studentIds.Contains(sc.StudentId))))
            .ToListAsync(ct);

        var createdBy = intervention.CreatedByUserId is { } u ? await db.Users.Where(x => x.Id == u).Select(x => x.FullName).FirstOrDefaultAsync(ct) : null;
        return new InterventionDto(Summary(intervention, labels, outcome.Summary), intervention.Description, createdBy, intervention.CreatedAt,
            students, outcome.Summary.Caveats, reassessments.OrderBy(r => r.Date).ToList());
    }

    /// <summary>One click: every item of an approved (or edited and approved) recommendation becomes an intervention.</summary>
    public Task<IReadOnlyList<InterventionSummaryDto>> CreateFromRecommendationAsync(Guid recommendationId, CancellationToken ct) =>
        CreateFromRecommendationAsync(recommendationId, new CreateFromRecommendationRequest(null), ct);

    /// <summary>The suggested start date for interventions in a term: today, or the term's last day once it is over.</summary>
    public async Task<DefaultStartDto> DefaultStartAsync(Guid termId, CancellationToken ct)
    {
        ManageScope();
        var term = await db.Terms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException(nameof(Term), termId);
        return new DefaultStartDto(DefaultStart(term.EndDate, Today()), term.StartDate, term.EndDate);
    }

    public static DateOnly DefaultStart(DateOnly? termEnd, DateOnly today) =>
        termEnd is { } end && today > end ? end : today;

    /// <summary>Pure: keeps only assessments dated before the start (undated ones count), so a baseline never
    /// includes work done during or after the intervention, such as an earlier reassessment.</summary>
    public static MasteryInput BeforeStart(MasteryInput input, DateOnly start)
    {
        var keep = input.Assessments.Where(a => a.Date is null || a.Date < start).Select(a => a.Id).ToHashSet();
        var sections = input.Sections.Where(s => keep.Contains(s.AssessmentId)).ToList();
        var sectionIds = sections.Select(s => s.Id).ToHashSet();
        return input with
        {
            Assessments = input.Assessments.Where(a => keep.Contains(a.Id)).ToList(),
            Sections = sections,
            Scores = input.Scores.Where(x => sectionIds.Contains(x.SectionId)).ToList(),
        };
    }

    private async Task<DateOnly> StartDateAsync(Guid termId, DateOnly? requested, CancellationToken ct)
    {
        var term = await db.Terms.AsNoTracking().FirstAsync(t => t.Id == termId, ct);
        var start = requested ?? DefaultStart(term.EndDate, Today());
        if (term.StartDate is { } termStart && start <= termStart)
        {
            throw ResultGen.Core.Results.GradingService.Invalid("startDate", [$"The start date must be after the term starts ({termStart:d MMM yyyy}), so there is evidence for a baseline."]);
        }
        return start;
    }

    public async Task<IReadOnlyList<InterventionSummaryDto>> CreateFromRecommendationAsync(Guid recommendationId, CreateFromRecommendationRequest request, CancellationToken ct)
    {
        var scope = ManageScope();
        var recommendation = await db.AIRecommendations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == recommendationId, ct)
            ?? throw new NotFoundException(nameof(AIRecommendation), recommendationId);
        var term = await insights.TermAsync(recommendation.TermId, ct);
        try
        {
            await insights.EnsureAssignedAsync(scope, term.AcademicSessionId, recommendation.SchoolClassId, recommendation.SubjectId, ct);
        }
        catch (ForbiddenException)
        {
            throw new NotFoundException(nameof(AIRecommendation), recommendationId);
        }

        if (recommendation.Status is not (RecommendationStatus.Approved or RecommendationStatus.Edited))
        {
            throw new ConflictException("Only an approved plan can be turned into interventions. Approve or edit it first.");
        }

        if (await db.Interventions.AnyAsync(i => i.SourceRecommendationId == recommendationId, ct))
        {
            throw new ConflictException("Interventions were already created from this plan.");
        }

        var plan = JsonSerializer.Deserialize<InterventionPlan>(recommendation.EditedJson ?? recommendation.OutputJson, InterventionEvidence.Json)!;
        var start = await StartDateAsync(recommendation.TermId, request.StartDate, ct);
        var data = await insights.LoadAsync(term, recommendation.SchoolClassId, recommendation.SubjectId, ct);
        var mastery = MasteryCalculator.Calculate(BeforeStart(data.Input, start));
        var byCode = data.Roster.ToDictionary(r => r.PseudonymCode, r => r.Id);
        var topicsByName = data.Input.Topics.ToDictionary(t => t.Name, t => t.Id, StringComparer.OrdinalIgnoreCase);

        var created = new List<Intervention>();
        foreach (var item in plan.Interventions)
        {
            if (!topicsByName.TryGetValue(item.TargetTopic, out var topicId)) continue;
            var studentIds = item.TargetStudents.Count == 0
                ? data.Roster.Select(r => r.Id).ToList()
                : item.TargetStudents.Where(byCode.ContainsKey).Select(c => byCode[c]).Distinct().ToList();
            if (studentIds.Count == 0) continue;

            var intervention = New(recommendation.TermId, recommendation.SchoolClassId, recommendation.SubjectId, topicId,
                Trim(item.Title, MaxTitle), Describe(item), start, start.AddDays(7 * item.DurationWeeks), mastery, studentIds);
            intervention.SourceRecommendationId = recommendationId;
            created.Add(intervention);
        }

        if (created.Count == 0) throw new ConflictException("None of the plan's items names a topic and students in this class.");

        db.AuditLogs.Add(AuditLog.Create(tenant, "intervention.created-from-recommendation", nameof(AIRecommendation), recommendationId,
            new { count = created.Count, ids = created.Select(c => c.Id) }));
        await db.SaveChangesAsync(ct);
        return await SummariesAsync(created.Select(c => c.Id).ToList(), ct);
    }

    public async Task<InterventionDto> CreateAsync(CreateInterventionRequest request, CancellationToken ct)
    {
        var scope = ManageScope();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > MaxTitle) errors.Add($"Give a title of at most {MaxTitle} characters.");
        if (request.Description is { Length: > MaxDescription }) errors.Add($"The description must be at most {MaxDescription} characters.");
        if (request.StudentIds is not { Count: > 0 }) errors.Add("Choose at least one student.");
        if (request.StartDate is { } s && request.EndDate is { } e && e < s) errors.Add("The end date must be on or after the start date.");
        if (errors.Count > 0) throw ResultGen.Core.Results.GradingService.Invalid("intervention", errors);

        var term = await insights.TermAsync(request.TermId, ct);
        if (!await db.SchoolClasses.AnyAsync(c => c.Id == request.SchoolClassId, ct)) throw new NotFoundException(nameof(SchoolClass), request.SchoolClassId);
        if (!await db.Topics.AnyAsync(t => t.Id == request.TopicId && t.SubjectId == request.SubjectId, ct)) throw new NotFoundException(nameof(Topic), request.TopicId);
        await insights.EnsureAssignedAsync(scope, term.AcademicSessionId, request.SchoolClassId, request.SubjectId, ct);

        var data = await insights.LoadAsync(term, request.SchoolClassId, request.SubjectId, ct);
        var roster = data.Roster.Select(r => r.Id).ToHashSet();
        var studentIds = request.StudentIds.Distinct().ToList();
        if (studentIds.Any(id => !roster.Contains(id)))
        {
            throw ResultGen.Core.Results.GradingService.Invalid("studentIds", ["Every student must be enrolled in this class."]);
        }

        var start = await StartDateAsync(request.TermId, request.StartDate, ct);
        var intervention = New(request.TermId, request.SchoolClassId, request.SubjectId, request.TopicId, request.Title.Trim(),
            string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(), start, request.EndDate,
            MasteryCalculator.Calculate(BeforeStart(data.Input, start)), studentIds);
        db.AuditLogs.Add(AuditLog.Create(tenant, "intervention.created", nameof(Intervention), intervention.Id, new { request.Title, students = studentIds.Count }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(intervention.Id, ct);
    }

    /// <summary>Creates a Diagnostic assessment for the intervention's topic (never part of term results); scores
    /// go in the usual grid. Returns the assessment id.</summary>
    public async Task<Guid> RecordReassessmentAsync(Guid id, RecordReassessmentRequest request, CancellationToken ct)
    {
        ManageScope();
        var intervention = await Visible().AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException(nameof(Intervention), id);
        var date = request.Date ?? Today();
        if (date < intervention.StartDate)
        {
            throw ResultGen.Core.Results.GradingService.Invalid("date", ["A reassessment must be dated on or after the intervention's start date."]);
        }

        var topicName = await db.Topics.Where(t => t.Id == intervention.TopicId).Select(t => t.Name).FirstAsync(ct);
        var currentTerm = await db.Terms.AsNoTracking().Where(t => t.IsCurrent).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        var detail = await assessments.CreateAsync(new CreateAssessmentRequest(
            currentTerm ?? intervention.TermId, intervention.SchoolClassId, intervention.SubjectId, AssessmentKind.Diagnostic, null,
            string.IsNullOrWhiteSpace(request.Title) ? $"Reassessment: {topicName}" : request.Title.Trim(), date, request.MaxScore,
            [new SectionInput(intervention.TopicId, request.MaxScore)]), ct);
        db.AuditLogs.Add(AuditLog.Create(tenant, "intervention.reassessment-recorded", nameof(Intervention), id, new { assessmentId = detail.Assessment.Id }));
        await db.SaveChangesAsync(ct);
        return detail.Assessment.Id;
    }

    public async Task<InterventionDto> SetStatusAsync(Guid id, SetInterventionStatusRequest request, CancellationToken ct)
    {
        ManageScope();
        if (!Enum.IsDefined(request.Status)) throw ResultGen.Core.Results.GradingService.Invalid("status", ["Unknown status."]);
        var visible = await Visible().AnyAsync(i => i.Id == id, ct);
        if (!visible) throw new NotFoundException(nameof(Intervention), id);
        var intervention = await db.Interventions.FirstAsync(i => i.Id == id, ct);
        var before = intervention.Status;
        intervention.Status = request.Status;
        if (request.Status == InterventionStatus.Completed && intervention.EndDate is null) intervention.EndDate = Today();
        db.AuditLogs.Add(AuditLog.Create(tenant, "intervention.status-changed", nameof(Intervention), id, new { before, after = request.Status }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---- shared with dashboards and parent reports ----

    /// <summary>Measured change for many interventions at once (no scope check: callers filter first).</summary>
    internal async Task<Dictionary<Guid, OutcomeResult>> OutcomesAsync(IReadOnlyList<Intervention> rows, CancellationToken ct)
    {
        var result = new Dictionary<Guid, OutcomeResult>();
        foreach (var intervention in rows)
        {
            var studentIds = intervention.Students.Select(s => s.StudentId).ToList();
            var scores = await ReassessmentSections(intervention)
                .SelectMany(s => db.SectionScores.Where(sc => sc.SectionId == s.Id && studentIds.Contains(sc.StudentId)),
                    (s, sc) => new { sc.StudentId, sc.Score, s.MaxScore, s.AssessmentId })
                .ToListAsync(ct);
            var byStudent = scores.GroupBy(s => s.StudentId).ToDictionary(g => g.Key, g => g.ToList());
            result[intervention.Id] = InterventionOutcomeCalculator.Calculate(intervention.Students.Select(s =>
            {
                var mine = byStudent.GetValueOrDefault(s.StudentId);
                return new OutcomeStudentInput(s.StudentId, s.BaselinePercent, mine?.Sum(m => m.Score), mine?.Sum(m => m.MaxScore),
                    mine?.Select(m => m.AssessmentId).Distinct().Count() ?? 0);
            }).ToList());
        }

        return result;
    }

    internal async Task<IReadOnlyList<InterventionSummaryDto>> SummariesAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var rows = await db.Interventions.Include(i => i.Students).AsNoTracking().Where(i => ids.Contains(i.Id)).ToListAsync(ct);
        var (labels, _) = await LabelsAsync(rows, ct);
        var outcomes = await OutcomesAsync(rows, ct);
        return rows.OrderBy(r => r.Title).Select(i => Summary(i, labels, outcomes[i.Id].Summary)).ToList();
    }

    /// <summary>Interventions the user may see: all for admins, assigned class and subject for teachers.</summary>
    internal IQueryable<Intervention> Visible()
    {
        var scope = tenant.RequireScope(Permissions.InterventionsManage);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Intervention tracking is for school staff.");
        var all = db.Interventions.AsQueryable();
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            all = all.Where(i => db.TeacherAssignments.Any(a =>
                a.TeacherUserId == userId && a.SchoolClassId == i.SchoolClassId && a.SubjectId == i.SubjectId &&
                db.Terms.Any(t => t.Id == i.TermId && t.AcademicSessionId == a.AcademicSessionId)));
        }

        return all;
    }

    // ---- helpers ----

    private PermissionScope ManageScope()
    {
        var scope = tenant.RequireScope(Permissions.InterventionsManage);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Intervention tracking is for school staff.");
        return scope;
    }

    /// <summary>Topic sections of Diagnostic assessments in the subject dated on or after the start (any class or term).</summary>
    private IQueryable<AssessmentSection> ReassessmentSections(Intervention intervention) =>
        db.AssessmentSections.AsNoTracking().Where(s =>
            s.TopicId == intervention.TopicId &&
            s.Assessment!.Kind == AssessmentKind.Diagnostic &&
            s.Assessment.SubjectId == intervention.SubjectId &&
            s.Assessment.Date != null && s.Assessment.Date >= intervention.StartDate);

    private Intervention New(Guid termId, Guid classId, Guid subjectId, Guid topicId, string title, string? description,
        DateOnly start, DateOnly? end, MasteryResult mastery, IReadOnlyList<Guid> studentIds)
    {
        var intervention = new Intervention
        {
            TermId = termId, SchoolClassId = classId, SubjectId = subjectId, TopicId = topicId, Title = title,
            Description = description, StartDate = start, EndDate = end, Status = InterventionStatus.Active,
            CreatedByUserId = tenant.UserId, CreatedAt = clock.GetUtcNow(),
        };
        foreach (var studentId in studentIds)
        {
            var topic = mastery.Students.FirstOrDefault(s => s.StudentId == studentId)?.Topics.FirstOrDefault(t => t.TopicId == topicId);
            intervention.Students.Add(new InterventionStudent
            {
                InterventionId = intervention.Id, StudentId = studentId,
                BaselinePercent = topic?.Percent, BaselineAssessmentCount = topic?.AssessmentCount ?? 0,
            });
        }

        db.Interventions.Add(intervention);
        return intervention;
    }

    private static string Describe(InterventionItem item) =>
        Trim($"{item.Grouping}: {string.Join("; ", item.Activities)}. Reassess: {item.HowToReassess}", MaxDescription);

    private static string Trim(string text, int max) => text.Length <= max ? text : text[..max];

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    private sealed record Labels(
        Dictionary<Guid, string> Terms, Dictionary<Guid, string> Classes, Dictionary<Guid, string> Subjects, Dictionary<Guid, string> Topics);

    private async Task<(Labels, int)> LabelsAsync(IReadOnlyList<Intervention> rows, CancellationToken ct)
    {
        var termIds = rows.Select(r => r.TermId).Distinct().ToList();
        var classIds = rows.Select(r => r.SchoolClassId).Distinct().ToList();
        var subjectIds = rows.Select(r => r.SubjectId).Distinct().ToList();
        var topicIds = rows.Select(r => r.TopicId).Distinct().ToList();
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id)).Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        return (new Labels(
            terms,
            await db.SchoolClasses.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct),
            await db.Subjects.AsNoTracking().Where(s => subjectIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct),
            await db.Topics.AsNoTracking().Where(t => topicIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct)), 0);
    }

    private static InterventionSummaryDto Summary(Intervention i, Labels l, OutcomeSummary o) =>
        new(i.Id, i.Title, i.Status, i.TermId, l.Terms.GetValueOrDefault(i.TermId, ""), i.SchoolClassId, l.Classes.GetValueOrDefault(i.SchoolClassId, ""),
            i.SubjectId, l.Subjects.GetValueOrDefault(i.SubjectId, ""), i.TopicId, l.Topics.GetValueOrDefault(i.TopicId, ""), i.StartDate, i.EndDate,
            o.Students, o.Reassessed, o.AverageChange, o.MedianChange, o.Improved, o.Same, o.Declined, o.NotYetReassessed, i.SourceRecommendationId);
}
