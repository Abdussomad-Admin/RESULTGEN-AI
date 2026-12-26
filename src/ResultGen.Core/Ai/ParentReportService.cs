using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Interventions;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

public sealed record DraftParentReportRequest(Guid TermId, Guid StudentId);

public sealed record ParentReportSummaryDto(
    Guid Id, RecommendationStatus Status, Guid TermId, string TermLabel, Guid StudentId, string StudentName, string ClassName,
    string Headline, DateTimeOffset CreatedAt, string? RequestedBy);

public sealed record ParentReportDto(
    ParentReportSummaryDto Info, string StudentFirstName, string PromptVersion, string Model, string? FallbackFromModel,
    ParentReportContent Report, ParentReportContent? EditedReport, ParentInsightInput Evidence,
    string? ReviewedBy, DateTimeOffset? ReviewedAt, string? ReviewNote, bool CanReview);

public sealed record EditParentReportRequest(ParentReportContent Report, string? Note);

/// <summary>What a parent sees: the approved wording only, with the child's first name added by our UI.</summary>
public sealed record ParentReportViewDto(Guid Id, string TermLabel, string ChildFirstName, DateTimeOffset? ApprovedAt, ParentReportContent Report);

public sealed record ActiveSupportDto(Guid InterventionId, string Subject, string Topic, string Title, DateOnly StartDate, DateOnly? EndDate);

public sealed record ChildCardDto(
    Guid StudentId, string FirstName, string FullName, string? ClassName, string? LatestTermLabel, decimal? LatestAverage,
    ParentReportViewDto? Report, IReadOnlyList<ActiveSupportDto> ActiveSupport);

/// <summary>
/// The Parent Insight agent (FR-6.2) and the parent's view of approved reports. Same orchestration as the Teacher
/// Intervention agent: computed evidence first, no name or pseudonym or school name in the prompt, versioned
/// prompt, validated output with one repair, model fallback, AIExecution logging, and a Pending report that a
/// teacher must approve before the parent can see it.
/// </summary>
public sealed class ParentReportService(
    IResultGenDbContext db,
    ITenantContext tenant,
    InsightsService insights,
    IAiModelProvider ai,
    AgentRunner runner,
    AiRateLimiter rateLimiter,
    NotificationWriter notifications, TimeProvider clock)
{
    public const string Agent = "parent-insight";
    public const int MaxStrengthTopics = 4;
    public const int MaxTopicsToWorkOn = 3;

    public async Task<ParentReportDto> DraftAsync(DraftParentReportRequest request, CancellationToken ct) =>
        await GetAsync((await RunAsync(request, AiRunMode.Now, ct))!.Value, ct);

    /// <summary>Same modes as InterventionService.RunAsync. Returns the report id.</summary>
    internal async Task<Guid?> RunAsync(DraftParentReportRequest request, AiRunMode mode, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.AiGenerate);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Parent reports are drafted by school staff.");
        var term = await insights.TermAsync(request.TermId, ct);
        var enrollment = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == request.StudentId && e.AcademicSessionId == term.AcademicSessionId)
            .Select(e => new { e.SchoolClassId, e.SchoolClass!.Level, e.SchoolClass.Name })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Student), request.StudentId);
        await EnsureTeachesClassAsync(scope, term.AcademicSessionId, enrollment.SchoolClassId, ct);

        var sheet = await db.ResultSheets.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TermId == term.Id && s.SchoolClassId == enrollment.SchoolClassId && s.Status == ResultSheetStatus.Published, ct)
            ?? throw new ConflictException("A parent report can be drafted only after this term's results are published for the class.");

        var input = await BuildInputAsync(term, enrollment.SchoolClassId, enrollment.Level, sheet.Id, request.StudentId, ct);
        if (input.Subjects.Count == 0) throw new ConflictException("This student has no published subject results this term.");

        if (!ai.IsConfigured) throw new ServiceUnavailableException("AI is not configured. Ask the administrator to set the Gemini API key.");
        var schoolId = tenant.SchoolId ?? throw new ForbiddenException("No school selected.");
        if (mode != AiRunMode.Background && !rateLimiter.TryAcquire(schoolId, ai.Settings.RequestsPerMinutePerSchool))
            throw new TooManyRequestsException("Your school has reached the AI request limit for this minute. Try again shortly.");
        if (mode == AiRunMode.Check) return null;

        var call = await runner.RunAsync(
            PromptLibrary.Load(PromptLibrary.ParentInsightV1),
            UserPrompt(input),
            raw =>
            {
                var validation = ParentReportValidator.Validate(raw, input);
                return (validation.Report, validation.Errors);
            },
            ct,
            mode == AiRunMode.Background ? ai.Settings.Background : ai.Settings.Interactive);

        var execution = new AIExecution
        {
            Agent = Agent, PromptVersion = PromptLibrary.ParentInsightV1, Model = call.Model, FallbackFromModel = call.FallbackFromModel,
            InputTokens = call.InputTokens, OutputTokens = call.OutputTokens, LatencyMs = call.LatencyMs, Attempts = call.Attempts,
            Status = call.Status, Error = call.Error, RequestedByUserId = tenant.UserId, CreatedAt = clock.GetUtcNow(),
        };
        db.AIExecutions.Add(execution);

        if (call.Value is null)
        {
            await db.SaveChangesAsync(ct);
            throw new UpstreamFailedException(call.Status switch
            {
                AiExecutionStatus.Timeout => "The AI model did not answer in time. Please try again.",
                AiExecutionStatus.InvalidOutput => "The AI model's report did not pass our language and format checks, so it was discarded. Please try again.",
                _ => "The AI service is busy or could not be reached. Please try again in a few minutes.",
            });
        }

        var report = new ParentReport
        {
            TermId = term.Id, StudentId = request.StudentId, SchoolClassId = enrollment.SchoolClassId,
            PromptVersion = PromptLibrary.ParentInsightV1, Model = call.Model, FallbackFromModel = call.FallbackFromModel,
            Status = RecommendationStatus.Pending,
            OutputJson = JsonSerializer.Serialize(call.Value, InterventionEvidence.Json),
            EvidenceJson = JsonSerializer.Serialize(input, InterventionEvidence.Json),
            RequestedByUserId = tenant.UserId, CreatedAt = clock.GetUtcNow(),
        };
        db.ParentReports.Add(report);
        execution.ParentReportId = report.Id;
        db.AuditLogs.Add(AuditLog.Create(tenant, "ai.parent-report.created", nameof(ParentReport), report.Id,
            new { Agent, studentId = request.StudentId, execution.Model, execution.FallbackFromModel, execution.LatencyMs }));
        await db.SaveChangesAsync(ct);
        return report.Id;
    }

    public static string UserPrompt(ParentInsightInput input) =>
        "Write the report for this child. Results (JSON):\n" + JsonSerializer.Serialize(input, InterventionEvidence.Json);

    // ---- staff review ----

    public async Task<IReadOnlyList<ParentReportSummaryDto>> ListAsync(RecommendationStatus? status, CancellationToken ct)
    {
        var rows = await VisibleAsync(ct);
        if (status is not null) rows = rows.Where(r => r.Status == status).ToList();
        return await SummariesAsync(rows, ct);
    }

    public async Task<int> PendingCountAsync(CancellationToken ct)
    {
        var role = tenant.Role;
        if (role is null || !RolePermissions.TryGetScope(role.Value, Permissions.AiReview, out var scope) || scope == PermissionScope.Linked) return 0;
        return (await VisibleAsync(ct)).Count(r => r.Status == RecommendationStatus.Pending);
    }

    public async Task<ParentReportDto> GetAsync(Guid id, CancellationToken ct)
    {
        var report = (await VisibleAsync(ct)).FirstOrDefault(r => r.Id == id) ?? throw new NotFoundException(nameof(ParentReport), id);
        var info = (await SummariesAsync([report], ct)).Single();
        var firstName = await db.Students.AsNoTracking().Where(s => s.Id == report.StudentId).Select(s => s.FirstName).FirstAsync(ct);
        var reviewer = report.ReviewedByUserId is { } r ? await db.Users.Where(u => u.Id == r).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        return new ParentReportDto(info, firstName, report.PromptVersion, report.Model, report.FallbackFromModel,
            Content(report.OutputJson), report.EditedJson is null ? null : Content(report.EditedJson),
            JsonSerializer.Deserialize<ParentInsightInput>(report.EvidenceJson, InterventionEvidence.Json)!,
            reviewer, report.ReviewedAt, report.ReviewNote, report.Status == RecommendationStatus.Pending);
    }

    public Task<ParentReportDto> ApproveAsync(Guid id, ReviewRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Approved, null, request.Note, ct);

    public Task<ParentReportDto> RejectAsync(Guid id, ReviewRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Note)) throw GradingService.Invalid("note", ["Please say briefly why the report is rejected."]);
        return ReviewAsync(id, RecommendationStatus.Rejected, null, request.Note, ct);
    }

    public Task<ParentReportDto> EditAndApproveAsync(Guid id, EditParentReportRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Edited, request.Report ?? throw GradingService.Invalid("report", ["The edited report is required."]), request.Note, ct);

    // ---- parents ----

    /// <summary>A card per child for the parent dashboard: latest published average, latest approved report, active support.</summary>
    public async Task<IReadOnlyList<ChildCardDto>> MyChildrenAsync(CancellationToken ct)
    {
        var userId = RequireParent();
        var children = await db.ParentStudentLinks.AsNoTracking().Where(l => l.ParentUserId == userId)
            .Select(l => new { l.Student!.Id, l.Student.FirstName, l.Student.LastName }).OrderBy(c => c.FirstName).ToListAsync(ct);

        var cards = new List<ChildCardDto>();
        foreach (var child in children)
        {
            var className = await db.Enrollments.AsNoTracking().Where(e => e.StudentId == child.Id && e.AcademicSession!.IsCurrent)
                .Select(e => e.SchoolClass!.Name).FirstOrDefaultAsync(ct);
            var latest = await db.StudentTermSummaries.AsNoTracking()
                .Where(s => s.StudentId == child.Id)
                .Join(db.ResultSheets.Where(r => r.Status == ResultSheetStatus.Published), s => s.ResultSheetId, r => r.Id,
                    (s, r) => new { s.Average, r.PublishedAt, Session = r.Term!.AcademicSession!.Name, TermName = r.Term.Name })
                .OrderByDescending(x => x.PublishedAt).FirstOrDefaultAsync(ct);
            var report = await db.ParentReports.AsNoTracking()
                .Where(r => r.StudentId == child.Id && (r.Status == RecommendationStatus.Approved || r.Status == RecommendationStatus.Edited))
                .OrderByDescending(r => r.ReviewedAt).FirstOrDefaultAsync(ct);
            var support = await db.Interventions.AsNoTracking()
                .Where(i => i.Status == InterventionStatus.Active && i.Students.Any(s => s.StudentId == child.Id))
                .OrderBy(i => i.StartDate)
                .Select(i => new ActiveSupportDto(i.Id,
                    db.Subjects.Where(s => s.Id == i.SubjectId).Select(s => s.Name).First(),
                    db.Topics.Where(t => t.Id == i.TopicId).Select(t => t.Name).First(), i.Title, i.StartDate, i.EndDate))
                .ToListAsync(ct);

            cards.Add(new ChildCardDto(child.Id, child.FirstName, $"{child.FirstName} {child.LastName}", className,
                latest is null ? null : TermLabels.Full(latest.Session, latest.TermName), latest?.Average,
                report is null ? null : await ViewAsync(report, child.FirstName, ct), support));
        }

        return cards;
    }

    /// <summary>An approved report for the parent's own child. Pending, rejected or another family's report: 404.</summary>
    public async Task<ParentReportViewDto> ForParentAsync(Guid id, CancellationToken ct)
    {
        var userId = RequireParent();
        var report = await db.ParentReports.AsNoTracking()
            .Where(r => r.Id == id && (r.Status == RecommendationStatus.Approved || r.Status == RecommendationStatus.Edited))
            .Where(r => db.ParentStudentLinks.Any(l => l.ParentUserId == userId && l.StudentId == r.StudentId))
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(ParentReport), id);
        var firstName = await db.Students.AsNoTracking().Where(s => s.Id == report.StudentId).Select(s => s.FirstName).FirstAsync(ct);
        return await ViewAsync(report, firstName, ct);
    }

    // ---- helpers ----

    internal async Task<ParentInsightInput> BuildInputAsync(InsightsService.TermInfo term, Guid classId, string classLevel, Guid sheetId, Guid studentId, CancellationToken ct)
    {
        var subjectResults = await db.StudentSubjectResults.AsNoTracking()
            .Where(r => r.ResultSheetId == sheetId && r.StudentId == studentId)
            .Join(db.Subjects, r => r.SubjectId, s => s.Id, (r, s) => new { s.Id, s.Name, r.Total, r.Grade })
            .OrderBy(x => x.Name).ToListAsync(ct);
        var average = await db.StudentTermSummaries.AsNoTracking()
            .Where(s => s.ResultSheetId == sheetId && s.StudentId == studentId).Select(s => s.Average).FirstOrDefaultAsync(ct);

        var strengths = new List<ParentTopicInput>();
        var toWorkOn = new List<ParentTopicInput>();
        foreach (var subject in subjectResults)
        {
            var data = await insights.LoadAsync(term, classId, subject.Id, ct, onlyStudent: studentId);
            var mastery = MasteryCalculator.Calculate(data.Input);
            var mine = mastery.Students.SingleOrDefault(s => s.StudentId == studentId);
            if (mine is null) continue;
            var names = data.Input.Topics.ToDictionary(t => t.Id, t => t.Name);
            foreach (var topic in mine.Topics.Where(t => t.Percent is not null))
            {
                var item = new ParentTopicInput(subject.Name, names[topic.TopicId], topic.Percent!.Value, topic.AssessmentCount);
                if (topic.Level == MasteryLevel.Strength) strengths.Add(item);
                else if (topic.Level == MasteryLevel.Gap) toWorkOn.Add(item);
            }
        }

        var support = await db.Interventions.AsNoTracking()
            .Where(i => i.Status != InterventionStatus.Planned && i.Students.Any(s => s.StudentId == studentId))
            .Select(i => new
            {
                Subject = db.Subjects.Where(s => s.Id == i.SubjectId).Select(s => s.Name).First(),
                Topic = db.Topics.Where(t => t.Id == i.TopicId).Select(t => t.Name).First(),
                i.Title,
            })
            .ToListAsync(ct);

        return new ParentInsightInput(
            classLevel,
            TermLabels.Full(term.SessionName, term.Name),
            subjectResults.Select(s => new ParentSubjectInput(s.Name, s.Total, s.Grade)).ToList(),
            average,
            strengths.OrderByDescending(s => s.Percent).Take(MaxStrengthTopics).ToList(),
            toWorkOn.OrderBy(s => s.Percent).Take(MaxTopicsToWorkOn).ToList(),
            support.Select(s => new ParentSupportInput(s.Subject, s.Topic, $"Small-group support in school: {s.Title}")).ToList());
    }

    private async Task<ParentReportDto> ReviewAsync(Guid id, RecommendationStatus decision, ParentReportContent? edited, string? note, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.AiReview);
        _ = (await VisibleAsync(ct)).FirstOrDefault(r => r.Id == id) ?? throw new NotFoundException(nameof(ParentReport), id);
        var report = await db.ParentReports.FirstAsync(r => r.Id == id, ct);
        if (report.Status != RecommendationStatus.Pending) throw new ConflictException($"This report was already reviewed ({report.Status}).");
        if (note is { Length: > 500 }) throw GradingService.Invalid("note", ["The note must be at most 500 characters."]);

        if (edited is not null)
        {
            var evidence = JsonSerializer.Deserialize<ParentInsightInput>(report.EvidenceJson, InterventionEvidence.Json)!;
            var errors = ParentReportValidator.Check(edited, evidence);
            if (errors.Count > 0) throw GradingService.Invalid("report", errors);
            report.EditedJson = JsonSerializer.Serialize(edited, InterventionEvidence.Json);
        }

        report.Status = decision;
        report.ReviewedByUserId = tenant.RequireUserId();
        report.ReviewedAt = clock.GetUtcNow();
        report.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        db.AuditLogs.Add(AuditLog.Create(tenant, $"ai.parent-report.{decision.ToString().ToLowerInvariant()}", nameof(ParentReport), id,
            new { hasNote = report.ReviewNote is not null }));
        if (decision != RecommendationStatus.Rejected)
        {
            await notifications.AddForStudentsAsync(NotificationType.ParentReport, id, [report.StudentId], (child, _) =>
                ($"A new report about {child} is ready", "Checked and approved by the teacher.", "/my-children"), ct, parentsOnly: true);
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Admins: the whole school. Teachers: students in a class they teach (any subject) that session.</summary>
    private async Task<List<ParentReport>> VisibleAsync(CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.AiReview);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("Report review is for school staff.");
        var all = db.ParentReports.AsNoTracking();
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            all = all.Where(r => db.TeacherAssignments.Any(a => a.TeacherUserId == userId && a.SchoolClassId == r.SchoolClassId &&
                db.Terms.Any(t => t.Id == r.TermId && t.AcademicSessionId == a.AcademicSessionId)));
        }

        return await all.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
    }

    private async Task EnsureTeachesClassAsync(PermissionScope scope, Guid sessionId, Guid classId, CancellationToken ct)
    {
        if (scope != PermissionScope.Assigned) return;
        var userId = tenant.RequireUserId();
        if (!await db.TeacherAssignments.AnyAsync(a => a.TeacherUserId == userId && a.SchoolClassId == classId && a.AcademicSessionId == sessionId, ct))
            throw new ForbiddenException("You do not teach this student's class.");
    }

    private Guid RequireParent()
    {
        if (tenant.RequireScope(Permissions.ResultsView) != PermissionScope.Linked)
            throw new ForbiddenException("This view is for parents. Staff review reports under AI reviews.");
        return tenant.RequireUserId();
    }

    private async Task<ParentReportViewDto> ViewAsync(ParentReport report, string firstName, CancellationToken ct)
    {
        var term = await db.Terms.AsNoTracking().Where(t => t.Id == report.TermId).Select(t => new { Session = t.AcademicSession!.Name, t.Name }).FirstAsync(ct);
        return new ParentReportViewDto(report.Id, TermLabels.Full(term.Session, term.Name), firstName, report.ReviewedAt, Content(report.EditedJson ?? report.OutputJson));
    }

    private static ParentReportContent Content(string json) => JsonSerializer.Deserialize<ParentReportContent>(json, InterventionEvidence.Json)!;

    private async Task<List<ParentReportSummaryDto>> SummariesAsync(IReadOnlyList<ParentReport> rows, CancellationToken ct)
    {
        var studentIds = rows.Select(r => r.StudentId).Distinct().ToList();
        var classIds = rows.Select(r => r.SchoolClassId).Distinct().ToList();
        var termIds = rows.Select(r => r.TermId).Distinct().ToList();
        var userIds = rows.Select(r => r.RequestedByUserId).OfType<Guid>().Distinct().ToList();
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.LastName + " " + s.FirstName, ct);
        var classes = await db.SchoolClasses.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id)).Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(r => new ParentReportSummaryDto(r.Id, r.Status, r.TermId, terms.GetValueOrDefault(r.TermId, ""), r.StudentId,
            students.GetValueOrDefault(r.StudentId, ""), classes.GetValueOrDefault(r.SchoolClassId, ""),
            Content(r.EditedJson ?? r.OutputJson).Headline, r.CreatedAt,
            r.RequestedByUserId is { } u ? users.GetValueOrDefault(u) : null)).ToList();
    }
}
