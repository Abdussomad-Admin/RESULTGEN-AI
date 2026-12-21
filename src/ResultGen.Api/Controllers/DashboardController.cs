using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Dashboard;

namespace ResultGen.Api.Controllers;

[Route("api/v1/dashboard")]
public sealed class DashboardController(DashboardService service) : ApiControllerBase
{
    /// <summary>Counts and setup progress for the signed-in user's school, within their scope.</summary>
    [HttpGet("summary")]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<DashboardSummaryDto> Summary(CancellationToken ct) => service.GetSummaryAsync(ct);
}
