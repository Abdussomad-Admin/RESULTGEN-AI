using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

/// <summary>How an AI service method runs (ADR-0013).</summary>
public enum AiRunMode
{
    /// <summary>Every check and the call, while the person waits (the original synchronous endpoints).</summary>
    Now,
    /// <summary>Every check and the rate limit, but no call: used when queueing a job, so errors show at once.</summary>
    Check,
    /// <summary>Checks again and calls with the longer background budget; run by the job worker.</summary>
    Background,
}

public enum AiJobKind { TeacherIntervention, ParentReport, Orchestration, SheetReading }
public enum AiJobStatus { Queued, Running, Succeeded, Failed }

/// <summary>
/// A queued AI request (ADR-0013). The page creates it and returns at once; <c>AiJobWorker</c> runs it with the
/// school, user and role stored here, so tenant filters and scope checks apply exactly as in a request. Lives
/// in the database, so a job survives an API restart.
/// </summary>
public sealed class AiJob : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public AiJobKind Kind { get; set; }
    public AiJobStatus Status { get; set; }

    /// <summary>The request body (term, class, subject or student ids). Never names.</summary>
    public required string RequestJson { get; set; }

    public Guid RequestedByUserId { get; set; }
    public SchoolRole RequestedByRole { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Runs { get; set; }

    /// <summary>The AIRecommendation or ParentReport created, or the OrchestrationRun (set when it is queued).</summary>
    public Guid? ResultId { get; set; }

    /// <summary>A message safe to show the person (never an exception's internals).</summary>
    public string? Error { get; set; }

    /// <summary>The HTTP status the synchronous endpoint would have returned for the failure (409, 502...).</summary>
    public int? ErrorStatus { get; set; }
}

public sealed record AiJobDto(
    Guid Id,
    AiJobKind Kind,
    AiJobStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    Guid? ResultId,
    string? Error,
    int? ErrorStatus);

/// <summary>Wakes the worker as soon as a job is queued, so it does not wait for the next poll.</summary>
public sealed class AiJobSignal
{
    private readonly SemaphoreSlim signal = new(0, int.MaxValue);
    public void Notify() => signal.Release();
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => signal.WaitAsync(timeout, ct);
}

/// <summary>Queues AI jobs for the person signed in, shows them their own jobs, and runs queued jobs for the
/// worker. All business rules stay in InterventionService and ParentReportService.</summary>
public sealed class AiJobService(
    IResultGenDbContext db,
    TenantContext tenant,
    InterventionService interventions,
    ParentReportService parentReports,
    OrchestrationService orchestration,
    ResultGen.Core.Scans.ScanService scans,
    AiJobSignal signal,
    NotificationWriter notifications, TimeProvider clock,
    ILogger<AiJobService> logger)
{
    /// <summary>A job left Running this long (the API stopped mid-call) is queued again.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(3);
    public const int MaxRuns = 2;

    /// <summary>A workflow makes several calls, so it may run longer. It is never started twice: its finished steps
    /// have already saved drafts.</summary>
    public static readonly TimeSpan OrchestrationStaleAfter = TimeSpan.FromMinutes(12);

    public async Task<AiJobDto> QueueInterventionsAsync(SuggestInterventionsRequest request, CancellationToken ct)
    {
        await interventions.RunAsync(request, AiRunMode.Check, ct);
        return await QueueAsync(AiJobKind.TeacherIntervention, JsonSerializer.Serialize(request), ct);
    }

    public async Task<AiJobDto> QueueParentReportAsync(DraftParentReportRequest request, CancellationToken ct)
    {
        await parentReports.RunAsync(request, AiRunMode.Check, ct);
        return await QueueAsync(AiJobKind.ParentReport, JsonSerializer.Serialize(request), ct);
    }

    /// <summary>Checks, saves the run with its waiting steps, and queues it. The page then polls the run itself.</summary>
    public async Task<OrchestrationRunDto> QueueRunAsync(StartRunRequest request, CancellationToken ct)
    {
        var run = await orchestration.CreateAsync(request, ct);
        await QueueAsync(AiJobKind.Orchestration, "{}", ct, run.Id);
        return await orchestration.GetAsync(run.Id, ct);
    }

    /// <summary>Stores a photo of a printed score sheet and queues its reading, in one SaveChanges.</summary>
    public async Task<Guid> QueueSheetAsync(Guid assessmentId, ResultGen.Core.Imports.ImportFile file, CancellationToken ct)
    {
        var scanId = await scans.AddAsync(assessmentId, file, ct);
        await QueueAsync(AiJobKind.SheetReading, "{}", ct, scanId);
        return scanId;
    }

    public async Task RetrySheetAsync(Guid scanId, CancellationToken ct)
    {
        await scans.CheckRetryAsync(scanId, ct);
        await QueueAsync(AiJobKind.SheetReading, "{}", ct, scanId);
    }

    private async Task<AiJobDto> QueueAsync(AiJobKind kind, string requestJson, CancellationToken ct, Guid? resultId = null)
    {
        var job = new AiJob
        {
            Kind = kind,
            Status = AiJobStatus.Queued,
            RequestJson = requestJson,
            RequestedByUserId = tenant.UserId ?? throw new ForbiddenException("Sign in first."),
            RequestedByRole = tenant.Role ?? throw new ForbiddenException("No school role."),
            CreatedAt = clock.GetUtcNow(),
            ResultId = resultId,
        };
        db.AiJobs.Add(job);
        await db.SaveChangesAsync(ct);
        signal.Notify();
        return ToDto(job);
    }

    /// <summary>Only the person who queued the job can see it (404 for anyone else, also in the same school).</summary>
    public async Task<AiJobDto> GetAsync(Guid id, CancellationToken ct)
    {
        var job = await db.AiJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id && j.RequestedByUserId == tenant.UserId, ct)
            ?? throw new NotFoundException(nameof(AiJob), id);
        return ToDto(job);
    }

    private static AiJobDto ToDto(AiJob j) =>
        new(j.Id, j.Kind, j.Status, j.CreatedAt, j.StartedAt, j.FinishedAt, j.ResultId, j.Error, j.ErrorStatus);

    /// <summary>
    /// For the worker, in a fresh scope with an empty tenant: claims the oldest queued job (any school), sets
    /// the tenant to the job's school, user and role, and runs it. Returns false when there was nothing to do.
    /// </summary>
    public async Task<bool> RunNextAsync(CancellationToken ct)
    {
        if (tenant.SchoolId is not null) throw new InvalidOperationException("RunNextAsync must run in a fresh scope.");
        var now = clock.GetUtcNow();

        // A job stuck in Running (API stopped during the call) goes back to the queue, at most MaxRuns times.
        await orchestration.FailInterruptedAsync(now - OrchestrationStaleAfter, now, ct);
        var staleBefore = now - StaleAfter;
        await db.AiJobs.IgnoreQueryFilters()
            .Where(j => j.Kind != AiJobKind.Orchestration && j.Status == AiJobStatus.Running && j.StartedAt < staleBefore && j.Runs < MaxRuns)
            .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, AiJobStatus.Queued), ct);
        await db.AiJobs.IgnoreQueryFilters()
            .Where(j => j.Kind != AiJobKind.Orchestration && j.Status == AiJobStatus.Running && j.StartedAt < staleBefore && j.Runs >= MaxRuns)
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, AiJobStatus.Failed)
                .SetProperty(j => j.Error, "The request was interrupted. Please try again.")
                .SetProperty(j => j.ErrorStatus, 502)
                .SetProperty(j => j.FinishedAt, now), ct);

        var next = await db.AiJobs.IgnoreQueryFilters().AsNoTracking()
            .Where(j => j.Status == AiJobStatus.Queued)
            .OrderBy(j => j.CreatedAt)
            .Select(j => new { j.Id })
            .FirstOrDefaultAsync(ct);
        if (next is null) return false;

        // Claim it; if another worker got there first, nothing changes and we look again next time.
        var claimed = await db.AiJobs.IgnoreQueryFilters()
            .Where(j => j.Id == next.Id && j.Status == AiJobStatus.Queued)
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, AiJobStatus.Running)
                .SetProperty(j => j.StartedAt, now)
                .SetProperty(j => j.Runs, j => j.Runs + 1), ct);
        if (claimed == 0) return true;

        var job = await db.AiJobs.IgnoreQueryFilters().FirstAsync(j => j.Id == next.Id, ct);
        tenant.Set(job.SchoolId, job.RequestedByUserId, job.RequestedByRole);

        try
        {
            job.ResultId = job.Kind switch
            {
                AiJobKind.TeacherIntervention => await interventions.RunAsync(
                    JsonSerializer.Deserialize<SuggestInterventionsRequest>(job.RequestJson)!, AiRunMode.Background, ct),
                AiJobKind.ParentReport => await parentReports.RunAsync(
                    JsonSerializer.Deserialize<DraftParentReportRequest>(job.RequestJson)!, AiRunMode.Background, ct),
                AiJobKind.SheetReading => await scans.ReadAsync(job.ResultId!.Value, ct),
                AiJobKind.Orchestration => await orchestration.ExecuteAsync(job.ResultId!.Value, ct),
                _ => throw new InvalidOperationException($"Unknown job kind {job.Kind}."),
            };
            job.Status = AiJobStatus.Succeeded;
            await NotifyAsync(job, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            job.Status = AiJobStatus.Failed;
            (job.ErrorStatus, job.Error) = ex switch
            {
                FluentValidation.ValidationException v => (400, string.Join(" ", v.Errors.Select(e => e.ErrorMessage).Distinct())),
                NotFoundException => (404, "The class, subject or student no longer exists."),
                ForbiddenException f => (403, f.Message),
                ConflictException c => (409, c.Message),
                ServiceUnavailableException s => (503, s.Message),
                UpstreamFailedException u => (502, u.Message),
                _ => (500, "Something went wrong while running the AI request. Please try again."),
            };
            if (job.ErrorStatus == 500) logger.LogError(ex, "AI job {JobId} failed", job.Id);
        }

        job.FinishedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Tells the person who asked that there is a draft to review. A run in which every step failed has none.</summary>
    private async Task NotifyAsync(AiJob job, CancellationToken ct)
    {
        if (job.Kind == AiJobKind.Orchestration && await db.OrchestrationRuns.AnyAsync(r => r.Id == job.ResultId && r.Status == RunStatus.Failed, ct)) return;
        var (title, link) = job.Kind switch
        {
            AiJobKind.TeacherIntervention => ("An AI support plan is ready for your review", $"/ai-reviews/{job.ResultId}"),
            AiJobKind.ParentReport => ("An AI parent report is ready for your review", $"/ai-reviews/parent-reports/{job.ResultId}"),
            AiJobKind.SheetReading => ("A score sheet is ready for you to check", $"/scans/{job.ResultId}"),
            _ => ("Your AI review is ready", $"/orchestration/{job.ResultId}"),
        };
        notifications.Add(NotificationType.AiDraftReady, job.Id, job.RequestedByUserId, title,
            job.Kind == AiJobKind.SheetReading ? "No mark is saved until you approve it." : "Nobody else sees a draft until you approve it.", link);
    }
}
