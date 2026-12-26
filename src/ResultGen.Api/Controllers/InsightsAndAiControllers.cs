using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResultGen.Api.Infrastructure;
using ResultGen.Api.Authorization;
using ResultGen.Core.Ai;
using ResultGen.Core.Identity;
using ResultGen.Core.Insights;

namespace ResultGen.Api.Controllers;

public sealed record InsightSettingsRequest(decimal GapThreshold);

[Route("api/v1/insights")]
public sealed class InsightsController(InsightsService service) : ApiControllerBase
{
    [HttpGet("options")]
    [HasPermission(Permissions.InsightsView)]
    public Task<IReadOnlyList<InsightOptionDto>> Options([FromQuery] Guid termId, CancellationToken ct) => service.OptionsAsync(termId, ct);

    [HttpGet("classes/{termId:guid}/{schoolClassId:guid}/{subjectId:guid}")]
    [HasPermission(Permissions.InsightsView)]
    public Task<ClassInsightsDto> Class(Guid termId, Guid schoolClassId, Guid subjectId, CancellationToken ct) =>
        service.ClassAsync(termId, schoolClassId, subjectId, ct);

    [HttpGet("students/{termId:guid}/{studentId:guid}")]
    [HasPermission(Permissions.InsightsView)]
    public Task<StudentInsightsDto> Student(Guid termId, Guid studentId, CancellationToken ct) => service.StudentAsync(termId, studentId, ct);

    [HttpGet("settings")]
    [HasPermission(Permissions.InsightsView)]
    public Task<InsightSettingsDto> Settings(CancellationToken ct) => service.SettingsAsync(ct);

    [HttpPut("settings")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<InsightSettingsDto> SaveSettings(InsightSettingsRequest request, CancellationToken ct) =>
        service.SaveSettingsAsync(request.GapThreshold, ct);
}

[Route("api/v1/ai")]
public sealed class AiController(InterventionService service) : ApiControllerBase
{
    [HttpGet("status")]
    [HasPermission(Permissions.InsightsView)]
    public AiStatusDto Status() => service.Status();

    /// <summary>Runs the Teacher Intervention agent on the class's computed evidence. The result is Pending.</summary>
    [HttpPost("interventions")]
    [HasPermission(Permissions.AiGenerate)]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public Task<RecommendationDto> Suggest(SuggestInterventionsRequest request, CancellationToken ct) => service.SuggestAsync(request, ct);

    [HttpGet("recommendations")]
    [HasPermission(Permissions.AiReview)]
    public Task<IReadOnlyList<RecommendationSummaryDto>> List([FromQuery] RecommendationStatus? status, CancellationToken ct) =>
        service.ListAsync(status, ct);

    [HttpGet("recommendations/{id:guid}")]
    [HasPermission(Permissions.AiReview)]
    public Task<RecommendationDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("recommendations/{id:guid}/approve")]
    [HasPermission(Permissions.AiReview)]
    public Task<RecommendationDto> Approve(Guid id, ReviewRequest request, CancellationToken ct) => service.ApproveAsync(id, request, ct);

    [HttpPost("recommendations/{id:guid}/edit")]
    [HasPermission(Permissions.AiReview)]
    public Task<RecommendationDto> EditAndApprove(Guid id, EditAndApproveRequest request, CancellationToken ct) =>
        service.EditAndApproveAsync(id, request, ct);

    [HttpPost("recommendations/{id:guid}/reject")]
    [HasPermission(Permissions.AiReview)]
    public Task<RecommendationDto> Reject(Guid id, ReviewRequest request, CancellationToken ct) => service.RejectAsync(id, request, ct);
}
