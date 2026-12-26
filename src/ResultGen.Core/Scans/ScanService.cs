using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Scans;

/// <param name="Problem">Why the reading failed. The sheet can then be read again or discarded.</param>
public sealed record ScanDto(
    Guid Id, Guid AssessmentId, string AssessmentName, string FileName, string ContentType, ScanStatus Status, string? Problem, string? Model, DateTimeOffset CreatedAt,
    IReadOnlyList<SheetColumn> Columns, IReadOnlyList<SheetStudent> Students, IReadOnlyList<ReviewRow> Rows);

public sealed record ScanFile(string ContentType, byte[] Content);

/// <summary>
/// Reads a printed score sheet with a vision model and lets a teacher check it (ADR-0021). Everybody who may enter this
/// assessment's scores may use it; ScoreService checks that, and saves the approved marks with its usual rules.
/// </summary>
public sealed class ScanService(IResultGenDbContext db, ITenantContext tenant, ScoreService scores, IAiModelProvider ai, AgentCaller caller, AiRateLimiter limiter, TimeProvider clock)
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Checks and stores the file. AiJobService queues the reading.</summary>
    internal async Task<Guid> AddAsync(Guid assessmentId, ImportFile file, CancellationToken ct)
    {
        await WritableGridAsync(assessmentId, ct);
        CheckAi();
        if (file.Length > MaxBytes) throw GradingService.Invalid("file", ["The file is larger than 5 MB. Take a smaller photo."]);
        using var copy = new MemoryStream();
        await file.Content.CopyToAsync(copy, ct);
        var content = copy.ToArray();
        var type = SheetReader.TypeOf(content) ?? throw GradingService.Invalid("file", ["Upload a photo (.jpg or .png) or a .pdf."]);

        var name = Path.GetFileName(file.FileName);
        var scan = new ScannedSheet
        {
            AssessmentId = assessmentId, FileName = name.Length > 200 ? name[..200] : name, ContentType = type, Content = content,
            Status = ScanStatus.Reading, UploadedByUserId = tenant.RequireUserId(), CreatedAt = clock.GetUtcNow(),
        };
        db.ScannedSheets.Add(scan);
        db.AuditLogs.Add(AuditLog.Create(tenant, "scan.uploaded", nameof(Assessment), assessmentId));
        return scan.Id; // saved together with the job
    }

    /// <summary>After a busy model. The file is still here, so it need not be uploaded again.</summary>
    internal async Task CheckRetryAsync(Guid id, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        CheckAi();
        if (scan.Status != ScanStatus.Reading || (await JobAsync(id, ct))?.Status != AiJobStatus.Failed) throw new ConflictException("This sheet is being read, or has been read already.");
    }

    /// <summary>For the job worker, with the role and school of the person who uploaded it.</summary>
    internal async Task<Guid> ReadAsync(Guid id, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        if (scan.Status != ScanStatus.Reading || scan.Content is null) return id;
        var columns = Columns(await WritableGridAsync(scan.AssessmentId, ct));

        // Only the column headings go with the picture. The class list stays here: names are matched by our own code.
        var prompt = "Score columns, in order:\n" + string.Join("\n", columns.Select((c, i) => $"{i + 1}. {c.Header}"));
        var call = await caller.CallAsync("sheet-reader", PromptLibrary.SheetReaderV1, prompt, raw => SheetReader.Validate(raw, columns.Count), ct, new DataContent(scan.Content, scan.ContentType));
        if (call.Value is null) throw new UpstreamFailedException($"{AgentCaller.Problem(call.Status)} Try again, or use the Excel template.");
        if (call.Value.Rows!.Count == 0) throw new ConflictException("No printed score table was found. Use a sharp, straight photo of the whole table.");

        scan.ReadingJson = JsonSerializer.Serialize(call.Value);
        scan.Model = call.Model;
        scan.Status = ScanStatus.NeedsReview;
        await db.SaveChangesAsync(ct);
        return id;
    }

    public async Task<ScanDto> GetAsync(Guid id, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        var grid = await scores.GetGridAsync(scan.AssessmentId, ct);
        var columns = Columns(grid);
        var students = grid.Students.Select(s => new SheetStudent(s.StudentId, s.AdmissionNumber, s.Name)).ToList();
        var problem = scan.Status == ScanStatus.Reading && await JobAsync(id, ct) is { Status: AiJobStatus.Failed } job ? job.Error : null;
        var rows = scan is { Status: ScanStatus.NeedsReview, ReadingJson: { } json } ? SheetReader.Match(JsonSerializer.Deserialize<SheetReading>(json)!, columns, students) : [];
        var a = grid.Assessment.Assessment;
        // If a column was added or removed since the reading, the cells no longer fit.
        if (rows.Any(r => r.Cells.Count != columns.Count)) throw new ConflictException("The assessment's columns changed. Discard this sheet and upload it again.");
        return new ScanDto(id, scan.AssessmentId, $"{a.ClassName} · {a.SubjectName} · {a.Title}", scan.FileName, scan.ContentType, scan.Status, problem, scan.Model, scan.CreatedAt, columns, students, rows);
    }

    public async Task<ScanFile> FileAsync(Guid id, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        return new ScanFile(scan.ContentType, scan.Content ?? throw new NotFoundException(nameof(ScannedSheet), id));
    }

    /// <summary>The only way from a sheet to a score: exactly the marks the person approved, with the same checks as typing them.
    /// Empty cells are left out, so a mark that could not be read never clears a saved one.</summary>
    public async Task<ScoreGridDto> ApproveAsync(Guid id, SaveScoresRequest request, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        if (scan.Status != ScanStatus.NeedsReview) throw new ConflictException("This sheet is not waiting for review.");
        var entries = (request.Scores ?? []).Where(s => s.Score is not null).ToList();
        if (entries.Count == 0) throw GradingService.Invalid("scores", ["There is no mark to import."]);
        Close(scan, ScanStatus.Imported, "scan.approved");
        try
        {
            return await scores.SaveAsync(scan.AssessmentId, new SaveScoresRequest(entries), ct); // one SaveChanges: the marks and the closed sheet, or neither
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This sheet has just been imported or discarded.");
        }
    }

    public async Task DiscardAsync(Guid id, CancellationToken ct)
    {
        var scan = await LoadAsync(id, ct);
        if (scan.Status is ScanStatus.Imported or ScanStatus.Discarded) return;
        Close(scan, ScanStatus.Discarded, "scan.discarded");
        await db.SaveChangesAsync(ct);
    }

    private void Close(ScannedSheet scan, ScanStatus status, string action)
    {
        scan.Status = status;
        scan.Content = null;
        scan.ReadingJson = null;
        scan.ReviewedByUserId = tenant.UserId;
        scan.ReviewedAt = clock.GetUtcNow();
        db.AuditLogs.Add(AuditLog.Create(tenant, action, nameof(Assessment), scan.AssessmentId));
    }

    private void CheckAi()
    {
        if (!ai.Settings.SheetReading) throw new ConflictException("Reading photos is switched off for this installation. Use the Excel template.");
        if (!ai.IsConfigured) throw new ServiceUnavailableException("AI is not configured. Ask the administrator to set the Gemini API key.");
        if (!limiter.TryAcquire(tenant.SchoolId ?? throw new ForbiddenException("No school selected."), ai.Settings.RequestsPerMinutePerSchool))
            throw new TooManyRequestsException("Your school has reached the AI request limit for this minute. Try again shortly.");
    }

    private async Task<ScannedSheet> LoadAsync(Guid id, CancellationToken ct)
    {
        var assessmentId = await db.ScannedSheets.Where(s => s.Id == id).Select(s => (Guid?)s.AssessmentId).FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(ScannedSheet), id);
        await scores.EnsureCanImportAsync(assessmentId, ct);
        return await db.ScannedSheets.FirstAsync(s => s.Id == id, ct);
    }

    private Task<AiJob?> JobAsync(Guid id, CancellationToken ct) =>
        db.AiJobs.AsNoTracking().Where(j => j.Kind == AiJobKind.SheetReading && j.ResultId == id).OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(ct);

    private async Task<ScoreGridDto> WritableGridAsync(Guid assessmentId, CancellationToken ct)
    {
        await scores.EnsureCanImportAsync(assessmentId, ct);
        var grid = await scores.GetGridAsync(assessmentId, ct);
        return grid.Assessment.Assessment.IsReadOnly ? throw new ConflictException("This assessment is locked or its results are published, so its scores cannot change.") : grid;
    }

    private static List<SheetColumn> Columns(ScoreGridDto grid) => grid.Assessment.Sections.Select(s => new SheetColumn(s.Id, ScoreCsv.SectionHeader(s.Label, s.MaxScore), s.MaxScore)).ToList();
}
