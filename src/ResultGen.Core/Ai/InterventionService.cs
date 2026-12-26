using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

public sealed record AiStatusDto(bool Configured, string? Model, string Message);

public sealed record RecommendationSummaryDto(
    Guid Id, string Agent, RecommendationStatus Status, Guid TermId, string TermLabel, Guid SchoolClassId, string ClassName,
    Guid SubjectId, string SubjectName, string Summary, int InterventionCount, DateTimeOffset CreatedAt, string? RequestedBy);

/// <summary>A pseudonym with the real name, resolved only for our own UI; the model never sees the name.</summary>
public sealed record PseudonymDto(string Code, Guid StudentId, string Name, string AdmissionNumber);

public sealed record RecommendationDto(
    RecommendationSummaryDto Info,
    string PromptVersion,
    string Model,
    string? FallbackFromModel,
    InterventionPlan Plan,
    InterventionPlan? EditedPlan,
    TeacherInterventionInput Evidence,
    IReadOnlyList<PseudonymDto> Students,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote,
    bool CanReview);

public sealed record SuggestInterventionsRequest(Guid TermId, Guid SchoolClassId, Guid SubjectId);

public sealed record ReviewRequest(string? Note);

public sealed record EditAndApproveRequest(InterventionPlan Plan, string? Note);

/// <summary>Builds the agent's input from computed evidence, with pseudonyms instead of names (FR-6.6).</summary>
public static class InterventionEvidence
{
    public static readonly JsonSerializerOptions Json = InterventionPlanValidator.Json;

    public static TeacherInterventionInput Build(
        string className, string subjectName, string termLabel, decimal threshold, MasteryResult result,
        IReadOnlyDictionary<Guid, string> pseudonyms)
    {
        var topics = result.TopicsWeakestFirst
            .Where(t => t.AverageMastery is not null)
            .Select(t => new InterventionTopicInput(t.Name, t.AverageMastery, t.StudentsWithData, t.StudentsBelowThreshold))
            .ToList();

        var weak = result.TopicsWeakestFirst
            .Select(t => new WeakTopicInput(t.Name, result.Students
                .Select(s => (Code: pseudonyms[s.StudentId], Mastery: s.Topics.Single(m => m.TopicId == t.TopicId)))
                .Where(x => x.Mastery.Level == MasteryLevel.Gap)
                .OrderBy(x => x.Mastery.Percent).ThenBy(x => x.Code, StringComparer.Ordinal)
                .Select(x => new InterventionStudentInput(x.Code, x.Mastery.Percent!.Value, x.Mastery.AssessmentCount, x.Mastery.LimitedEvidence))
                .ToList()))
            .Where(t => t.StudentsBelowThreshold.Count > 0)
            .ToList();

        return new TeacherInterventionInput(className, subjectName, termLabel, threshold, result.Students.Count, topics, weak);
    }

    public static string UserPrompt(TeacherInterventionInput input) =>
        "Evidence for this class (JSON). Student codes are pseudonyms.\n" +
        JsonSerializer.Serialize(input, Json) +
        "\n\nPropose interventions now. Reply with the JSON object only.";
}

/// <summary>
/// The orchestrator for the Teacher Intervention agent (Day 4 plan, part B) and the human review of its
/// output (FR-6.4). Typed C#, not an LLM: compute evidence, stop if there is too little, pseudonymise, call the
/// agent, validate, save as Pending, log every call.
/// </summary>
public sealed class InterventionService(
    IResultGenDbContext db,
    ITenantContext tenant,
    InsightsService insights,
    IAiModelProvider ai,
    AgentRunner runner,
    AiRateLimiter rateLimiter,
    TimeProvider clock)
{
    public const string Agent = "teacher-intervention";

    public AiStatusDto Status() => ai.IsConfigured
        ? new AiStatusDto(true, ai.Settings.Model, ai.Settings.HasFallback
            ? $"AI is ready ({ai.Settings.Model}, backup {ai.Settings.FallbackModel})."
            : $"AI is ready ({ai.Settings.Model}).")
        : new AiStatusDto(false, null, "AI is not configured. Everything else works; ask the administrator to set the Gemini API key.");

    public async Task<RecommendationDto> SuggestAsync(SuggestInterventionsRequest request, CancellationToken ct) =>
        await GetAsync((await RunAsync(request, AiRunMode.Now, ct))!.Value, ct);

    /// <summary>Now: checks, rate limit and call while the person waits. Check: every check and the rate limit,
    /// but no call (the background job will make it). Background: checks again (data may have changed) and calls
    /// with the longer job budget; the rate limit was taken when the job was queued. Returns the recommendation id.</summary>
    internal async Task<Guid?> RunAsync(SuggestInterventionsRequest request, AiRunMode mode, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.AiGenerate);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("AI suggestions are for school staff.");
        var term = await insights.TermAsync(request.TermId, ct);
        var className = await db.SchoolClasses.AsNoTracking().Where(c => c.Id == request.SchoolClassId).Select(c => c.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(SchoolClass), request.SchoolClassId);
        var subjectName = await db.Subjects.AsNoTracking().Where(s => s.Id == request.SubjectId).Select(s => s.Name).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Subject), request.SubjectId);
        await insights.EnsureAssignedAsync(scope, term.AcademicSessionId, request.SchoolClassId, request.SubjectId, ct);

        // 1-2. Evidence first; no evidence, no AI call.
        var data = await insights.LoadAsync(term, request.SchoolClassId, request.SubjectId, ct);
        var result = MasteryCalculator.Calculate(data.Input);
        if (!result.EnoughData) throw new ConflictException(result.NotEnoughDataReason!);

        // 3. Pseudonymise.
        var pseudonyms = data.Roster.ToDictionary(r => r.Id, r => r.PseudonymCode);
        var input = InterventionEvidence.Build(className, subjectName, TermLabels.Full(term.SessionName, term.Name), data.Input.Threshold, result, pseudonyms);
        if (input.WeakTopics.Count == 0)
        {
            throw new ConflictException($"No student is below the {data.Input.Threshold:0.#}% gap threshold in any topic, so there is nothing to suggest.");
        }

        if (!ai.IsConfigured) throw new ServiceUnavailableException(Status().Message);
        var schoolId = tenant.SchoolId!.Value;
        if (mode != AiRunMode.Background && !rateLimiter.TryAcquire(schoolId, ai.Settings.RequestsPerMinutePerSchool))
        {
            throw new TooManyRequestsException("Your school has reached the AI request limit for this minute. Try again shortly.");
        }
        if (mode == AiRunMode.Check) return null;

        // 4-5. Call and validate (one repair attempt inside the runner).
        var call = await runner.RunAsync(
            PromptLibrary.Load(PromptLibrary.TeacherInterventionV1),
            InterventionEvidence.UserPrompt(input),
            raw =>
            {
                var validation = InterventionPlanValidator.Validate(raw, input);
                return (validation.Plan, validation.Errors);
            },
            ct,
            mode == AiRunMode.Background ? ai.Settings.Background : ai.Settings.Interactive);

        var execution = new AIExecution
        {
            Agent = Agent,
            PromptVersion = PromptLibrary.TeacherInterventionV1,
            Model = call.Model,
            FallbackFromModel = call.FallbackFromModel,
            InputTokens = call.InputTokens,
            OutputTokens = call.OutputTokens,
            LatencyMs = call.LatencyMs,
            Attempts = call.Attempts,
            Status = call.Status,
            Error = call.Error,
            RequestedByUserId = tenant.UserId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.AIExecutions.Add(execution);

        if (call.Value is null)
        {
            // 7. Failed calls are logged; nothing is saved as a recommendation.
            await db.SaveChangesAsync(ct);
            throw new UpstreamFailedException(call.Status switch
            {
                AiExecutionStatus.Timeout => "The AI model did not answer in time. Please try again.",
                AiExecutionStatus.InvalidOutput => "The AI model's answer did not pass our safety and format checks, so it was discarded. Please try again.",
                _ => ai.Settings.HasFallback
                    ? "The AI service is busy (the main and backup models are unavailable). Please try again in a few minutes."
                    : "The AI service could not be reached or is busy. Please try again later.",
            });
        }

        // 6. Save as Pending.
        var recommendation = new AIRecommendation
        {
            Agent = Agent,
            PromptVersion = PromptLibrary.TeacherInterventionV1,
            Model = call.Model,
            FallbackFromModel = call.FallbackFromModel,
            TermId = request.TermId,
            SchoolClassId = request.SchoolClassId,
            SubjectId = request.SubjectId,
            Status = RecommendationStatus.Pending,
            OutputJson = JsonSerializer.Serialize(call.Value, InterventionEvidence.Json),
            EvidenceJson = JsonSerializer.Serialize(input, InterventionEvidence.Json),
            RequestedByUserId = tenant.UserId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.AIRecommendations.Add(recommendation);
        execution.RecommendationId = recommendation.Id;
        db.AuditLogs.Add(AuditLog.Create(tenant, "ai.recommendation.created", nameof(AIRecommendation), recommendation.Id,
            new { Agent, className, subjectName, execution.Model, execution.FallbackFromModel, execution.LatencyMs }));
        await db.SaveChangesAsync(ct);
        return recommendation.Id;
    }

    public async Task<IReadOnlyList<RecommendationSummaryDto>> ListAsync(RecommendationStatus? status, CancellationToken ct)
    {
        var rows = await VisibleAsync(ct);
        if (status is not null) rows = rows.Where(r => r.Status == status).ToList();
        return await SummariesAsync(rows, ct);
    }

    public async Task<int> PendingCountAsync(CancellationToken ct)
    {
        var role = tenant.Role;
        if (role is null || !RolePermissions.Has(role.Value, Permissions.AiReview)) return 0;
        return (await VisibleAsync(ct)).Count(r => r.Status == RecommendationStatus.Pending);
    }

    public async Task<RecommendationDto> GetAsync(Guid id, CancellationToken ct)
    {
        var recommendation = (await VisibleAsync(ct)).FirstOrDefault(r => r.Id == id)
            ?? throw new NotFoundException(nameof(AIRecommendation), id);
        var info = (await SummariesAsync([recommendation], ct)).Single();
        var evidence = JsonSerializer.Deserialize<TeacherInterventionInput>(recommendation.EvidenceJson, InterventionEvidence.Json)!;
        var codes = evidence.AllPseudonyms().ToList();
        var students = await db.Students.AsNoTracking().Where(s => codes.Contains(s.PseudonymCode))
            .OrderBy(s => s.PseudonymCode)
            .Select(s => new PseudonymDto(s.PseudonymCode, s.Id, s.LastName + " " + s.FirstName, s.AdmissionNumber))
            .ToListAsync(ct);
        var reviewer = recommendation.ReviewedByUserId is { } reviewerId
            ? await db.Users.Where(u => u.Id == reviewerId).Select(u => u.FullName).FirstOrDefaultAsync(ct)
            : null;

        return new RecommendationDto(
            info,
            recommendation.PromptVersion,
            recommendation.Model,
            recommendation.FallbackFromModel,
            JsonSerializer.Deserialize<InterventionPlan>(recommendation.OutputJson, InterventionEvidence.Json)!,
            recommendation.EditedJson is null ? null : JsonSerializer.Deserialize<InterventionPlan>(recommendation.EditedJson, InterventionEvidence.Json),
            evidence,
            students,
            reviewer,
            recommendation.ReviewedAt,
            recommendation.ReviewNote,
            recommendation.Status == RecommendationStatus.Pending);
    }

    public Task<RecommendationDto> ApproveAsync(Guid id, ReviewRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Approved, null, request.Note, ct);

    public Task<RecommendationDto> RejectAsync(Guid id, ReviewRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Note))
        {
            throw ResultGen.Core.Results.GradingService.Invalid("note", ["Please say briefly why the plan is rejected."]);
        }

        return ReviewAsync(id, RecommendationStatus.Rejected, null, request.Note, ct);
    }

    public Task<RecommendationDto> EditAndApproveAsync(Guid id, EditAndApproveRequest request, CancellationToken ct) =>
        ReviewAsync(id, RecommendationStatus.Edited, request.Plan ?? throw ResultGen.Core.Results.GradingService.Invalid("plan", ["The edited plan is required."]),
            request.Note, ct);

    private async Task<RecommendationDto> ReviewAsync(Guid id, RecommendationStatus decision, InterventionPlan? edited, string? note, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.AiReview);
        var visible = (await VisibleAsync(ct)).FirstOrDefault(r => r.Id == id) ?? throw new NotFoundException(nameof(AIRecommendation), id);
        var recommendation = await db.AIRecommendations.FirstAsync(r => r.Id == visible.Id, ct);
        if (recommendation.Status != RecommendationStatus.Pending)
        {
            throw new ConflictException($"This recommendation was already reviewed ({recommendation.Status}).");
        }

        if (note is { Length: > 500 }) throw ResultGen.Core.Results.GradingService.Invalid("note", ["The note must be at most 500 characters."]);

        if (edited is not null)
        {
            var evidence = JsonSerializer.Deserialize<TeacherInterventionInput>(recommendation.EvidenceJson, InterventionEvidence.Json)!;
            var errors = InterventionPlanValidator.Check(edited, evidence);
            if (errors.Count > 0) throw ResultGen.Core.Results.GradingService.Invalid("plan", errors);
            recommendation.EditedJson = JsonSerializer.Serialize(edited, InterventionEvidence.Json);
        }

        recommendation.Status = decision;
        recommendation.ReviewedByUserId = tenant.RequireUserId();
        recommendation.ReviewedAt = clock.GetUtcNow();
        recommendation.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        db.AuditLogs.Add(AuditLog.Create(tenant, $"ai.recommendation.{decision.ToString().ToLowerInvariant()}", nameof(AIRecommendation), id,
            new { hasNote = recommendation.ReviewNote is not null }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Recommendations the user may see: the whole school for admins, assigned class and subject for teachers.</summary>
    private async Task<List<AIRecommendation>> VisibleAsync(CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.AiReview);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("AI recommendations are for school staff.");
        var all = db.AIRecommendations.AsNoTracking();
        if (scope == PermissionScope.Assigned)
        {
            var userId = tenant.RequireUserId();
            all = all.Where(r => db.TeacherAssignments.Any(a =>
                a.TeacherUserId == userId && a.SchoolClassId == r.SchoolClassId && a.SubjectId == r.SubjectId &&
                db.Terms.Any(t => t.Id == r.TermId && t.AcademicSessionId == a.AcademicSessionId)));
        }

        return await all.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
    }

    private async Task<List<RecommendationSummaryDto>> SummariesAsync(IReadOnlyList<AIRecommendation> rows, CancellationToken ct)
    {
        var classIds = rows.Select(r => r.SchoolClassId).Distinct().ToList();
        var subjectIds = rows.Select(r => r.SubjectId).Distinct().ToList();
        var termIds = rows.Select(r => r.TermId).Distinct().ToList();
        var userIds = rows.Select(r => r.RequestedByUserId).OfType<Guid>().Distinct().ToList();
        var classes = await db.SchoolClasses.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var subjects = await db.Subjects.AsNoTracking().Where(s => subjectIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id))
                .Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        return rows.Select(r =>
        {
            var plan = JsonSerializer.Deserialize<InterventionPlan>(r.EditedJson ?? r.OutputJson, InterventionEvidence.Json)!;
            return new RecommendationSummaryDto(r.Id, r.Agent, r.Status, r.TermId, terms.GetValueOrDefault(r.TermId, ""),
                r.SchoolClassId, classes.GetValueOrDefault(r.SchoolClassId, ""), r.SubjectId, subjects.GetValueOrDefault(r.SubjectId, ""),
                plan.Summary, plan.Interventions.Count, r.CreatedAt,
                r.RequestedByUserId is { } u ? users.GetValueOrDefault(u) : null);
        }).ToList();
    }
}
