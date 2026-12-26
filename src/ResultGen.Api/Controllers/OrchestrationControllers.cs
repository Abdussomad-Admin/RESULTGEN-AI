using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResultGen.Api.Authorization;
using ResultGen.Api.Infrastructure;
using ResultGen.Core.Ai;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Identity;

namespace ResultGen.Api.Controllers;

/// <summary>AI workflows (ADR-0015): starting one returns 202 at once, and the page polls the run.</summary>
[Route("api/v1/ai/orchestration/runs")]
public sealed class OrchestrationController(OrchestrationService service, AiJobService jobs) : ApiControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.AiGenerate)]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IActionResult> Start(StartRunRequest request, CancellationToken ct)
    {
        var run = await jobs.QueueRunAsync(request, ct);
        return AcceptedAtAction(nameof(Get), new { id = run.Info.Id }, run);
    }

    [HttpGet]
    [HasPermission(Permissions.AiReview)]
    public Task<IReadOnlyList<OrchestrationRunSummaryDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AiReview)]
    public Task<OrchestrationRunDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    /// <summary>A teacher accepts a suggested topic for a section that has none.</summary>
    [HttpPost("{id:guid}/topic-suggestions")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<OrchestrationRunDto> ApplyTopic(Guid id, ApplyTopicRequest request, CancellationToken ct) => service.ApplyTopicAsync(id, request, ct);
}

[Route("api/v1/ai/learning-paths")]
public sealed class LearningPathsController(LearningPathService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.AiReview)]
    public Task<IReadOnlyList<LearningPathSummaryDto>> List([FromQuery] RecommendationStatus? status, CancellationToken ct) => service.ListAsync(status, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AiReview)]
    public Task<LearningPathDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("{id:guid}/approve")]
    [HasPermission(Permissions.AiReview)]
    public Task<LearningPathDto> Approve(Guid id, ReviewRequest request, CancellationToken ct) => service.ApproveAsync(id, request, ct);

    [HttpPost("{id:guid}/edit")]
    [HasPermission(Permissions.AiReview)]
    public Task<LearningPathDto> EditAndApprove(Guid id, EditLearningPathRequest request, CancellationToken ct) => service.EditAndApproveAsync(id, request, ct);

    [HttpPost("{id:guid}/reject")]
    [HasPermission(Permissions.AiReview)]
    public Task<LearningPathDto> Reject(Guid id, ReviewRequest request, CancellationToken ct) => service.RejectAsync(id, request, ct);
}
