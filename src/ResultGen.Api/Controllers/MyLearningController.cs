using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;

namespace ResultGen.Api.Controllers;

/// <summary>The signed-in student's own page. No endpoint here takes a student id.</summary>
[Route("api/v1/my-learning")]
[HasPermission(Permissions.SelfView)]
public sealed class MyLearningController(MyLearningService service, ResultGen.Core.Insights.StudentProgressService progress) : ApiControllerBase
{
    [HttpGet]
    public Task<MyLearningDto> Get(CancellationToken ct) => service.GetAsync(ct);

    /// <summary>The student's own marks over every published term, with topics that stay weak.</summary>
    [HttpGet("progress")]
    public Task<ResultGen.Core.Insights.StudentProgressDto> Progress(CancellationToken ct) => progress.MineAsync(ct);

    [HttpPut("activities/{id:guid}")]
    public async Task<IActionResult> Mark(Guid id, MarkDoneRequest request, CancellationToken ct)
    {
        await service.MarkAsync(id, request, ct);
        return NoContent();
    }
}
