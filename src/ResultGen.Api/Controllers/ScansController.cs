using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Scans;

namespace ResultGen.Api.Controllers;

/// <summary>Printed score sheets read by AI and checked by a person (ADR-0021).</summary>
[HasPermission(Permissions.ScoresImport)]
public sealed class ScansController(ScanService service, AiJobService jobs) : ApiControllerBase
{
    private const long UploadLimit = ScanService.MaxBytes + 64 * 1024;

    [HttpPost("api/v1/assessments/{id:guid}/scans")]
    [RequestSizeLimit(UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit)]
    public async Task<ActionResult<ScanDto>> Upload(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var scanId = await jobs.QueueSheetAsync(id, new ImportFile(file.FileName, file.Length, stream), ct);
        return Accepted($"/api/v1/scans/{scanId}", await service.GetAsync(scanId, ct));
    }

    [HttpGet("api/v1/scans/{id:guid}")]
    public Task<ScanDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("api/v1/scans/{id:guid}/file")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var file = await service.FileAsync(id, ct);
        return File(file.Content, file.ContentType);
    }

    [HttpPost("api/v1/scans/{id:guid}/retry")]
    public async Task<ScanDto> Retry(Guid id, CancellationToken ct)
    {
        await jobs.RetrySheetAsync(id, ct);
        return await service.GetAsync(id, ct);
    }

    [HttpPost("api/v1/scans/{id:guid}/approve")]
    public Task<ScoreGridDto> Approve(Guid id, SaveScoresRequest request, CancellationToken ct) => service.ApproveAsync(id, request, ct);

    [HttpPost("api/v1/scans/{id:guid}/discard")]
    public async Task<IActionResult> Discard(Guid id, CancellationToken ct)
    {
        await service.DiscardAsync(id, ct);
        return NoContent();
    }
}
