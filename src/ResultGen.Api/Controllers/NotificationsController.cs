using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Notifications;

namespace ResultGen.Api.Controllers;

/// <summary>The signed-in person's own notifications (ADR-0019).</summary>
[Route("api/v1/notifications")]
[Authorize(Policy = Policies.SchoolMember)]
public sealed class NotificationsController(NotificationService service) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<NotificationDto>> List([FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) => service.ListAsync(page, pageSize, ct);

    [HttpGet("unread-count")]
    public Task<UnreadCountDto> UnreadCount(CancellationToken ct) => service.UnreadCountAsync(ct);

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await service.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        await service.MarkAllReadAsync(ct);
        return NoContent();
    }
}

/// <summary>Marks of released assessments, for the student and their parents. The service decides whose.</summary>
[Route("api/v1/released-results")]
[Authorize(Policy = Policies.SchoolMember)]
public sealed class ReleasedResultsController(ReleaseService service) : ApiControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ReleasedResultDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{assessmentId:guid}/{studentId:guid}")]
    public Task<ReleasedResultDto> Get(Guid assessmentId, Guid studentId, CancellationToken ct) => service.GetAsync(assessmentId, studentId, ct);
}
