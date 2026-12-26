using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai.Orchestration;

/// <summary>ClassTermReview and TopicCheck need a class and subject; StudentLearningPath a student and subject; ParentUpdate a student.</summary>
public sealed record StartRunRequest(WorkflowKind Workflow, Guid TermId, Guid? SchoolClassId, Guid? SubjectId, Guid? StudentId);

public sealed record ApplyTopicRequest(string? Section, string? Topic);

public sealed record OrchestrationRunSummaryDto(
    Guid Id, WorkflowKind Workflow, RunStatus Status, string TermLabel, string ClassName, string? SubjectName, string? StudentName,
    string? RequestedBy, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, int StepCount, int StepsFinished);

public sealed record OrchestrationStepDto(
    string Key, IReadOnlyList<string> WaitsFor, StepStatus Status, string? Message, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt,
    string? Model, string? FallbackFromModel, string? PromptVersion, int? Attempts, int? ModelLatencyMs, long? InputTokens, long? OutputTokens,
    JsonElement? Evidence, JsonElement? Output, string? ResultKind, Guid? ResultId);

/// <param name="Students">Codes in the evidence with the real names, resolved for our own page only.</param>
/// <param name="MappedSections">Sections that had no topic at the time of the run and have one now.</param>
public sealed record OrchestrationRunDto(
    OrchestrationRunSummaryDto Info, IReadOnlyList<OrchestrationStepDto> Steps, IReadOnlyList<PseudonymDto> Students, IReadOnlyList<string> MappedSections);

/// <summary>
/// The central orchestrator (ADR-0015): starts named workflows, runs their agents in dependency order through
/// <see cref="WorkflowEngine"/>, and records every step. Which agents run is decided by this code, never by a model.
/// Each step gets its own DI scope and so its own DbContext (they are not thread-safe), with the run's school, user
/// and role, so tenant filters and teacher scope apply inside every step.
/// </summary>
public sealed class OrchestrationService(
    IResultGenDbContext db, ITenantContext tenant, InsightsService insights, IAiModelProvider ai, AiRateLimiter rateLimiter,
    QuestionService questions, IServiceScopeFactory scopes, TimeProvider clock, ILogger<OrchestrationService> logger)
{
    /// <summary>Longer than the runner's own limits (main model plus backup), so a slow model is normally handled there.</summary>
    private TimeSpan StepTimeout => TimeSpan.FromSeconds(ai.Settings.Background.PrimarySeconds + ai.Settings.Background.FallbackSeconds + 30);

    // ---- start ----

    /// <summary>Every check a person should hear about at once, then the run with its waiting steps. Not saved here:
    /// AiJobService saves it together with its job, so a run can never wait without a job.</summary>
    internal async Task<OrchestrationRun> CreateAsync(StartRunRequest request, CancellationToken ct)
    {
        var scope = tenant.RequireScope(Permissions.AiGenerate);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("AI workflows are for school staff.");
        if (!Enum.IsDefined(request.Workflow)) throw GradingService.Invalid("workflow", ["Unknown workflow."]);
        var term = await insights.TermAsync(request.TermId, ct);
        var classId = await CheckTargetAsync(scope, term, request, ct);

        var perStudent = request.Workflow is WorkflowKind.ClassTermReview or WorkflowKind.TopicCheck ? null : request.StudentId;
        var subjectId = request.Workflow == WorkflowKind.ParentUpdate ? null : request.SubjectId;
        if (await db.OrchestrationRuns.AnyAsync(r => r.Workflow == request.Workflow && r.TermId == request.TermId && r.SchoolClassId == classId &&
                r.SubjectId == subjectId && r.StudentId == perStudent && (r.Status == RunStatus.Queued || r.Status == RunStatus.Running), ct))
        {
            throw new ConflictException("This workflow is already running. Open it in the list below.");
        }

        if (!ai.IsConfigured) throw new ServiceUnavailableException("AI is not configured. Ask the administrator to set the Gemini API key.");
        var run = new OrchestrationRun
        {
            Workflow = request.Workflow, Status = RunStatus.Queued, TermId = request.TermId, SchoolClassId = classId,
            SubjectId = subjectId, StudentId = perStudent, RequestedByUserId = tenant.RequireUserId(), CreatedAt = clock.GetUtcNow(),
        };
        run.Steps.AddRange(WorkflowEngine.InOrder(Steps(run)).Select((s, i) => new OrchestrationStep
        {
            RunId = run.Id, Key = s.Key, Order = i, WaitsFor = string.Join(',', s.Needs.Concat(s.After).Distinct()), Status = StepStatus.Waiting,
        }));

        // The parent report check has already taken its one request.
        if (request.Workflow != WorkflowKind.ParentUpdate && !rateLimiter.TryAcquire(tenant.SchoolId!.Value, ai.Settings.RequestsPerMinutePerSchool, run.Steps.Count))
            throw new TooManyRequestsException("Your school has reached the AI request limit for this minute. Try again shortly.");

        db.OrchestrationRuns.Add(run);
        db.AuditLogs.Add(AuditLog.Create(tenant, "ai.orchestration.started", nameof(OrchestrationRun), run.Id, new { workflow = run.Workflow.ToString() }));
        return run;
    }

    private async Task<Guid> CheckTargetAsync(PermissionScope scope, InsightsService.TermInfo term, StartRunRequest request, CancellationToken ct)
    {
        if (request.Workflow is WorkflowKind.ClassTermReview or WorkflowKind.TopicCheck)
        {
            if (request.SchoolClassId is not { } classId || request.SubjectId is not { } subjectId) throw GradingService.Invalid("request", ["Choose a class and a subject."]);
            if (!await db.SchoolClasses.AnyAsync(c => c.Id == classId, ct)) throw new NotFoundException(nameof(SchoolClass), classId);
            if (!await db.Subjects.AnyAsync(s => s.Id == subjectId, ct)) throw new NotFoundException(nameof(Subject), subjectId);
            await insights.EnsureAssignedAsync(scope, term.AcademicSessionId, classId, subjectId, ct);
            if (!await db.Assessments.AnyAsync(a => a.TermId == term.Id && a.SchoolClassId == classId && a.SubjectId == subjectId, ct))
                throw new ConflictException("There are no assessments for this class, subject and term yet.");
            return classId;
        }

        if (request.StudentId is not { } studentId) throw GradingService.Invalid("request", ["Choose a student."]);
        await using var checks = NewScope();
        if (request.Workflow == WorkflowKind.StudentLearningPath)
        {
            if (request.SubjectId is not { } subject) throw GradingService.Invalid("request", ["Choose a subject."]);
            return await checks.ServiceProvider.GetRequiredService<LearningPathService>().CheckAsync(new(term.Id, studentId, subject), ct);
        }

        await checks.ServiceProvider.GetRequiredService<ParentReportService>().RunAsync(new(term.Id, studentId), AiRunMode.Check, ct);
        return await db.Enrollments.Where(e => e.StudentId == studentId && e.AcademicSessionId == term.AcademicSessionId).Select(e => e.SchoolClassId).FirstAsync(ct);
    }

    // ---- workflows ----

    /// <summary>The named workflows. Order and parallelism follow from Needs and After.</summary>
    private List<WorkflowStep> Steps(OrchestrationRun run)
    {
        const string assess = ClassReviewAgents.AssessmentIntelligence, analyse = ClassReviewAgents.PerformanceAnalysis,
            gaps = ClassReviewAgents.LearningGapDetection, progress = ClassReviewAgents.ProgressMonitoring,
            plan = InterventionService.Agent, path = LearningPathService.Agent;
        var (term, schoolClass, subject) = (run.TermId, run.SchoolClassId, run.SubjectId ?? Guid.Empty);

        return run.Workflow switch
        {
            WorkflowKind.ClassTermReview =>
            [
                Step(assess, [], [], (s, _, ct) => Agents(s).AssessAsync(term, schoolClass, subject, ct)),
                Step(analyse, [], [assess], (s, _, ct) => Agents(s).AnalyseAsync(term, schoolClass, subject, ct)),
                Step(gaps, [], [assess], (s, _, ct) => Agents(s).DetectGapsAsync(term, schoolClass, subject, ct)),
                Step(plan, [gaps], [analyse], async (s, _, ct) =>
                {
                    if (await s.GetRequiredService<IResultGenDbContext>().AIRecommendations.AnyAsync(r => r.TermId == term && r.SchoolClassId == schoolClass &&
                            r.SubjectId == subject && r.Status == RecommendationStatus.Pending, ct))
                        throw new ConflictException("A support plan for this class and subject is already waiting for review.");
                    return Draft("recommendation", await s.GetRequiredService<InterventionService>().RunAsync(new(term, schoolClass, subject), AiRunMode.Background, ct));
                }),
                Step(path, [gaps], [analyse], async (s, context, ct) =>
                {
                    var paths = s.GetRequiredService<LearningPathService>();
                    var student = await paths.NextStudentAsync(term, subject, context.Evidence<GapDetection>(gaps), ct);
                    return Draft("learning-path", await paths.DraftAsync(new(term, student, subject), ct));
                }),
                Step(progress, [], [plan, path], (s, _, ct) => Agents(s).MonitorAsync(term, schoolClass, subject, ct)),
            ],
            WorkflowKind.TopicCheck => [Step(assess, [], [], (s, _, ct) => Agents(s).AssessAsync(term, schoolClass, subject, ct))],
            WorkflowKind.StudentLearningPath =>
            [
                Step(path, [], [], async (s, _, ct) => Draft("learning-path",
                    await s.GetRequiredService<LearningPathService>().DraftAsync(new(term, run.StudentId!.Value, subject), ct))),
            ],
            WorkflowKind.ParentUpdate =>
            [
                Step(ParentReportService.Agent, [], [], async (s, _, ct) => Draft("parent-report",
                    await s.GetRequiredService<ParentReportService>().RunAsync(new(term, run.StudentId!.Value), AiRunMode.Background, ct))),
            ],
            _ => throw new InvalidOperationException($"Unknown workflow {run.Workflow}."),
        };

        static ClassReviewAgents Agents(IServiceProvider s) => s.GetRequiredService<ClassReviewAgents>();
        static StepOutcome Draft(string kind, Guid? id) => new(StepStatus.Succeeded, "Saved as a draft. A teacher must review it.") { ResultKind = kind, ResultId = id };

        WorkflowStep Step(string key, string[] needs, string[] after, Func<IServiceProvider, StepContext, CancellationToken, Task<StepOutcome>> work) =>
            new(key, needs, after, StepTimeout, async (context, ct) =>
            {
                await using var scope = NewScope();
                try
                {
                    return await work(scope.ServiceProvider, context, ct);
                }
                finally
                {
                    // The model call this step logged, if any: also when the call failed.
                    if (scope.ServiceProvider.GetRequiredService<IResultGenDbContext>().AIExecutions.Local.LastOrDefault() is { } execution)
                        await SaveStepAsync(run.Id, key, step => Copy(execution, step));
                }
            });
    }

    // ---- run ----

    /// <summary>Starts a workflow and waits for it, without the job queue. For the demo seed; pages use AiJobService.</summary>
    public async Task<OrchestrationRunDto> RunNowAsync(StartRunRequest request, CancellationToken ct)
    {
        var run = await CreateAsync(request, ct);
        await db.SaveChangesAsync(ct);
        await ExecuteAsync(run.Id, ct);
        return await GetAsync(run.Id, ct);
    }

    /// <summary>For the job worker: runs a queued run to its end. Returns the run id.</summary>
    internal async Task<Guid> ExecuteAsync(Guid runId, CancellationToken ct)
    {
        var run = await db.OrchestrationRuns.FirstOrDefaultAsync(r => r.Id == runId, ct) ?? throw new NotFoundException(nameof(OrchestrationRun), runId);
        run.Status = RunStatus.Running;
        run.StartedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);

        var outcomes = await WorkflowEngine.RunAsync(Steps(run),
            step => SaveStepAsync(runId, step.Key, s => { s.Status = StepStatus.Running; s.StartedAt = clock.GetUtcNow(); }),
            (step, outcome) => SaveStepAsync(runId, step.Key, s =>
            {
                s.Status = outcome.Status;
                s.Message = outcome.Message;
                s.FinishedAt = clock.GetUtcNow();
                s.EvidenceJson = outcome.Evidence is { } e ? JsonSerializer.Serialize(e, e.GetType(), InterventionEvidence.Json) : null;
                s.OutputJson = outcome.Output is { } o ? JsonSerializer.Serialize(o, o.GetType(), InterventionEvidence.Json) : null;
                s.ResultKind = outcome.ResultKind;
                s.ResultId = outcome.ResultId;
            }),
            (step, ex) => logger.LogError(ex, "Step {Step} of run {RunId} failed", step.Key, runId),
            ct);

        run.Status = Overall(outcomes.Values.Select(o => o.Status).ToList());
        run.FinishedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return runId;
    }

    /// <summary>Skipped steps are normal, so only failed and partial ones count against the run.</summary>
    public static RunStatus Overall(IReadOnlyCollection<StepStatus> steps)
    {
        if (steps.All(s => s is StepStatus.Succeeded or StepStatus.Skipped)) return RunStatus.Succeeded;
        return steps.Any(s => s is StepStatus.Succeeded or StepStatus.Partial) ? RunStatus.PartlySucceeded : RunStatus.Failed;
    }

    /// <summary>For the worker, any school: closes runs that were cut off when the API stopped.</summary>
    internal async Task FailInterruptedAsync(DateTimeOffset startedBefore, DateTimeOffset now, CancellationToken ct)
    {
        const string message = "The run was interrupted. Please start it again.";
        var stale = db.OrchestrationRuns.IgnoreQueryFilters().Where(r => r.Status == RunStatus.Running && r.StartedAt < startedBefore);
        await db.OrchestrationSteps.IgnoreQueryFilters()
            .Where(s => (s.Status == StepStatus.Waiting || s.Status == StepStatus.Running) && stale.Any(r => r.Id == s.RunId))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, StepStatus.Failed).SetProperty(s => s.Message, message).SetProperty(s => s.FinishedAt, now), ct);
        await stale.ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, RunStatus.Failed).SetProperty(r => r.FinishedAt, now), ct);
        await db.AiJobs.IgnoreQueryFilters()
            .Where(j => j.Kind == AiJobKind.Orchestration && j.Status == AiJobStatus.Running && j.StartedAt < startedBefore)
            .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, AiJobStatus.Failed).SetProperty(j => j.Error, message)
                .SetProperty(j => j.ErrorStatus, 502).SetProperty(j => j.FinishedAt, now), ct);
    }

    private AsyncServiceScope NewScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant.SchoolId, tenant.UserId, tenant.Role);
        return scope;
    }

    /// <summary>Steps finish at the same time, so each change is saved in its own scope, and also after a timeout.</summary>
    private async Task SaveStepAsync(Guid runId, string key, Action<OrchestrationStep> change)
    {
        await using var scope = NewScope();
        var own = scope.ServiceProvider.GetRequiredService<IResultGenDbContext>();
        change(await own.OrchestrationSteps.FirstAsync(s => s.RunId == runId && s.Key == key, CancellationToken.None));
        await own.SaveChangesAsync(CancellationToken.None);
    }

    private static void Copy(AIExecution execution, OrchestrationStep step)
    {
        step.Model = execution.Model;
        step.FallbackFromModel = execution.FallbackFromModel;
        step.PromptVersion = execution.PromptVersion;
        step.Attempts = execution.Attempts;
        step.ModelLatencyMs = execution.LatencyMs;
        step.InputTokens = execution.InputTokens;
        step.OutputTokens = execution.OutputTokens;
    }

    // ---- read ----

    public async Task<IReadOnlyList<OrchestrationRunSummaryDto>> ListAsync(CancellationToken ct) =>
        await SummariesAsync(await Visible().AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync(ct), ct);

    public async Task<OrchestrationRunDto> GetAsync(Guid id, CancellationToken ct)
    {
        var run = await Visible().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException(nameof(OrchestrationRun), id);
        var steps = await db.OrchestrationSteps.AsNoTracking().Where(s => s.RunId == id).OrderBy(s => s.Order).ToListAsync(ct);
        var gapJson = steps.FirstOrDefault(s => s.Key == ClassReviewAgents.LearningGapDetection)?.EvidenceJson;
        var codes = gapJson is null ? [] : JsonSerializer.Deserialize<GapDetection>(gapJson, InterventionEvidence.Json)!.PriorityStudents.ToList();
        var students = await db.Students.AsNoTracking().Where(s => codes.Contains(s.PseudonymCode)).OrderBy(s => s.PseudonymCode)
            .Select(s => new PseudonymDto(s.PseudonymCode, s.Id, s.LastName + " " + s.FirstName, s.AdmissionNumber)).ToListAsync(ct);
        var assessJson = steps.FirstOrDefault(s => s.Key == ClassReviewAgents.AssessmentIntelligence)?.EvidenceJson;
        var unmapped = assessJson is null ? [] : JsonSerializer.Deserialize<AssessmentCheck>(assessJson, InterventionEvidence.Json)!.Unmapped.ToList();
        var sectionIds = unmapped.Select(s => s.SectionId).ToList();
        var mapped = await db.AssessmentSections.Where(s => sectionIds.Contains(s.Id) && s.TopicId != null).Select(s => s.Id).ToListAsync(ct);
        mapped.AddRange(await db.QuestionTopicMappings.Where(m => sectionIds.Contains(m.QuestionId)).Select(m => m.QuestionId).ToListAsync(ct));
        return new OrchestrationRunDto((await SummariesAsync([run], ct)).Single(), steps.Select(s => new OrchestrationStepDto(
            s.Key, s.WaitsFor.Split(',', StringSplitOptions.RemoveEmptyEntries), s.Status, s.Message, s.StartedAt, s.FinishedAt,
            s.Model, s.FallbackFromModel, s.PromptVersion, s.Attempts, s.ModelLatencyMs, s.InputTokens, s.OutputTokens,
            Json(s.EvidenceJson), Json(s.OutputJson), s.ResultKind, s.ResultId)).ToList(), students,
            unmapped.Where(s => mapped.Contains(s.SectionId)).Select(s => s.Section).ToList());

        static JsonElement? Json(string? json) => json is null ? null : JsonSerializer.Deserialize<JsonElement>(json);
    }

    /// <summary>
    /// A person accepts a suggested topic (or picks another of the subject's topics) for a section that has none. Only
    /// the topic is filled in: marks and scores stay as they are, so term results cannot change.
    /// </summary>
    public async Task<OrchestrationRunDto> ApplyTopicAsync(Guid id, ApplyTopicRequest request, CancellationToken ct)
    {
        var run = await Visible().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException(nameof(OrchestrationRun), id);
        var json = await db.OrchestrationSteps.Where(s => s.RunId == id && s.Key == ClassReviewAgents.AssessmentIntelligence).Select(s => s.EvidenceJson).FirstOrDefaultAsync(ct);
        var check = json is null ? null : JsonSerializer.Deserialize<AssessmentCheck>(json, InterventionEvidence.Json);
        var sectionId = check?.Unmapped.FirstOrDefault(s => s.Section == request.Section)?.SectionId
            ?? throw GradingService.Invalid("section", ["Choose one of the sections without a topic."]);
        var topicId = await db.Topics.Where(t => t.SubjectId == run.SubjectId && t.Name == request.Topic).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
            ?? throw GradingService.Invalid("topic", ["Choose one of the subject's topics."]);
        if (await db.AssessmentQuestions.AnyAsync(q => q.Id == sectionId, ct))
        {
            await questions.AcceptTopicAsync(sectionId, topicId, ct);
            db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.topic-mapped", nameof(AssessmentQuestion), sectionId, new { topic = request.Topic, runId = id }));
            await db.SaveChangesAsync(ct);
            return await GetAsync(id, ct);
        }

        var section = await db.AssessmentSections.Include(s => s.Assessment).FirstOrDefaultAsync(s => s.Id == sectionId, ct)
            ?? throw new ConflictException("This section was changed after the run. Start a new review.");
        var term = await insights.TermAsync(run.TermId, ct);
        await db.EnsureAssignedAsync(tenant, Permissions.ScoresEnter, run.SchoolClassId, run.SubjectId!.Value, term.AcademicSessionId, ct);
        if (section.TopicId is not null) throw new ConflictException("This section already has a topic.");
        if (await db.AssessmentQuestions.AnyAsync(q => q.AssessmentId == section.AssessmentId, ct))
            throw new ConflictException("This assessment is now marked by question. Choose the topics of its questions instead.");
        if (section.Assessment!.Status == AssessmentStatus.Locked) throw new ConflictException("This assessment is locked. An admin must unlock it first.");

        section.TopicId = topicId;
        db.AuditLogs.Add(AuditLog.Create(tenant, "assessment.topic-mapped", nameof(Assessment), section.AssessmentId, new { sectionId, topic = request.Topic, runId = id }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Admins: the whole school. Teachers: runs for a class and subject they teach (any subject for a parent update).</summary>
    private IQueryable<OrchestrationRun> Visible()
    {
        var scope = tenant.RequireScope(Permissions.AiReview);
        if (scope == PermissionScope.Linked) throw new ForbiddenException("AI workflows are for school staff.");
        if (scope == PermissionScope.School) return db.OrchestrationRuns;
        var userId = tenant.RequireUserId();
        return db.OrchestrationRuns.Where(r => db.TeacherAssignments.Any(a =>
            a.TeacherUserId == userId && a.SchoolClassId == r.SchoolClassId && (r.SubjectId == null || a.SubjectId == r.SubjectId) &&
            db.Terms.Any(t => t.Id == r.TermId && t.AcademicSessionId == a.AcademicSessionId)));
    }

    private async Task<List<OrchestrationRunSummaryDto>> SummariesAsync(IReadOnlyList<OrchestrationRun> runs, CancellationToken ct)
    {
        var ids = runs.Select(r => r.Id).ToList();
        var termIds = runs.Select(r => r.TermId).Distinct().ToList();
        var classIds = runs.Select(r => r.SchoolClassId).Distinct().ToList();
        var subjectIds = runs.Select(r => r.SubjectId).OfType<Guid>().Distinct().ToList();
        var studentIds = runs.Select(r => r.StudentId).OfType<Guid>().Distinct().ToList();
        var userIds = runs.Select(r => r.RequestedByUserId).OfType<Guid>().Distinct().ToList();
        var counts = (await db.OrchestrationSteps.AsNoTracking().Where(s => ids.Contains(s.RunId)).Select(s => new { s.RunId, s.FinishedAt }).ToListAsync(ct)).ToLookup(s => s.RunId);
        var terms = (await db.Terms.AsNoTracking().Where(t => termIds.Contains(t.Id)).Select(t => new { t.Id, Session = t.AcademicSession!.Name, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TermLabels.Full(t.Session, t.Name));
        var classes = await db.SchoolClasses.AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var subjects = await db.Subjects.AsNoTracking().Where(s => subjectIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.LastName + " " + s.FirstName, ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return runs.Select(r => new OrchestrationRunSummaryDto(r.Id, r.Workflow, r.Status, terms.GetValueOrDefault(r.TermId, ""), classes.GetValueOrDefault(r.SchoolClassId, ""),
            r.SubjectId is { } s ? subjects.GetValueOrDefault(s) : null, r.StudentId is { } st ? students.GetValueOrDefault(st) : null,
            r.RequestedByUserId is { } u ? users.GetValueOrDefault(u) : null, r.CreatedAt, r.StartedAt, r.FinishedAt,
            counts[r.Id].Count(), counts[r.Id].Count(c => c.FinishedAt is not null))).ToList();
    }
}
