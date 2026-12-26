using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResultGen.Api.Infrastructure;
using ResultGen.Api.Authorization;
using ResultGen.Core.Ai;
using ResultGen.Core.Dashboard;
using ResultGen.Core.Identity;
using ResultGen.Core.Interventions;

namespace ResultGen.Api.Controllers;

public sealed record ReassessmentCreatedDto(Guid AssessmentId);

[Route("api/v1/interventions")]
public sealed class InterventionsController(InterventionTrackingService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<IReadOnlyList<InterventionSummaryDto>> List([FromQuery] InterventionStatus? status, CancellationToken ct) => service.ListAsync(status, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<InterventionDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<InterventionDto> Create(CreateInterventionRequest request, CancellationToken ct) => service.CreateAsync(request, ct);

    [HttpPost("from-recommendation/{recommendationId:guid}")]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<IReadOnlyList<InterventionSummaryDto>> FromRecommendation(Guid recommendationId, [FromBody] CreateFromRecommendationRequest? request, CancellationToken ct) =>
        service.CreateFromRecommendationAsync(recommendationId, request ?? new CreateFromRecommendationRequest(null), ct);

    [HttpGet("default-start/{termId:guid}")]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<DefaultStartDto> DefaultStart(Guid termId, CancellationToken ct) => service.DefaultStartAsync(termId, ct);

    [HttpPost("{id:guid}/reassessments")]
    [HasPermission(Permissions.InterventionsManage)]
    public async Task<ReassessmentCreatedDto> RecordReassessment(Guid id, RecordReassessmentRequest request, CancellationToken ct) =>
        new(await service.RecordReassessmentAsync(id, request, ct));

    [HttpPut("{id:guid}/status")]
    [HasPermission(Permissions.InterventionsManage)]
    public Task<InterventionDto> SetStatus(Guid id, SetInterventionStatusRequest request, CancellationToken ct) => service.SetStatusAsync(id, request, ct);
}

[Route("api/v1/ai/parent-reports")]
public sealed class ParentReportsController(ParentReportService service) : ApiControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.AiGenerate)]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public Task<ParentReportDto> Draft(DraftParentReportRequest request, CancellationToken ct) => service.DraftAsync(request, ct);

    [HttpGet]
    [HasPermission(Permissions.AiReview)]
    public Task<IReadOnlyList<ParentReportSummaryDto>> List([FromQuery] RecommendationStatus? status, CancellationToken ct) => service.ListAsync(status, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AiReview)]
    public Task<ParentReportDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("{id:guid}/approve")]
    [HasPermission(Permissions.AiReview)]
    public Task<ParentReportDto> Approve(Guid id, ReviewRequest request, CancellationToken ct) => service.ApproveAsync(id, request, ct);

    [HttpPost("{id:guid}/edit")]
    [HasPermission(Permissions.AiReview)]
    public Task<ParentReportDto> EditAndApprove(Guid id, EditParentReportRequest request, CancellationToken ct) => service.EditAndApproveAsync(id, request, ct);

    [HttpPost("{id:guid}/reject")]
    [HasPermission(Permissions.AiReview)]
    public Task<ParentReportDto> Reject(Guid id, ReviewRequest request, CancellationToken ct) => service.RejectAsync(id, request, ct);
}

/// <summary>The parent's own view (results.view, Linked scope only).</summary>
[Route("api/v1/my-children")]
public sealed class MyChildrenController(ParentReportService service, LearningPathService paths) : ApiControllerBase
{
    [HttpGet("learning-paths")]
    [HasPermission(Permissions.ResultsView)]
    public Task<IReadOnlyList<LearningPathViewDto>> LearningPaths(CancellationToken ct) => paths.ForMyChildrenAsync(ct);

    [HttpGet]
    [HasPermission(Permissions.ResultsView)]
    public Task<IReadOnlyList<ChildCardDto>> Cards(CancellationToken ct) => service.MyChildrenAsync(ct);

    [HttpGet("reports/{id:guid}")]
    [HasPermission(Permissions.ResultsView)]
    public Task<ParentReportViewDto> Report(Guid id, CancellationToken ct) => service.ForParentAsync(id, ct);
}

[Route("api/v1/dashboard/learning")]
public sealed class LearningDashboardController(LearningDashboardService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.InsightsView)]
    public Task<LearningDashboardDto> Get(CancellationToken ct) => service.GetAsync(ct);
}

/// <summary>Background AI requests (ADR-0013): queue returns 202 at once, the page polls the job.</summary>
[Route("api/v1/ai/jobs")]
public sealed class AiJobsController(AiJobService service) : ApiControllerBase
{
    [HttpPost("interventions")]
    [HasPermission(Permissions.AiGenerate)]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IActionResult> QueueInterventions(SuggestInterventionsRequest request, CancellationToken ct)
    {
        var job = await service.QueueInterventionsAsync(request, ct);
        return AcceptedAtAction(nameof(Get), new { id = job.Id }, job);
    }

    [HttpPost("parent-reports")]
    [HasPermission(Permissions.AiGenerate)]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IActionResult> QueueParentReport(DraftParentReportRequest request, CancellationToken ct)
    {
        var job = await service.QueueParentReportAsync(request, ct);
        return AcceptedAtAction(nameof(Get), new { id = job.Id }, job);
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AiGenerate)]
    public Task<AiJobDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);
}
