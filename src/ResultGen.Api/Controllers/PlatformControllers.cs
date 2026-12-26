using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResultGen.Api.Authorization;
using ResultGen.Api.Infrastructure;
using ResultGen.Core.Platform;

namespace ResultGen.Api.Controllers;

/// <summary>For the platform owner only: create schools and invite their admins (ADR-0018).</summary>
[Route("api/v1/platform/schools")]
[Authorize(Policy = Policies.PlatformOwner)]
public sealed class PlatformController(PlatformService service) : ApiControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<PlatformSchoolDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<InviteCreatedDto>> Create(CreateSchoolRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateSchoolAsync(request, ct));

    [HttpPost("{id:guid}/invites")]
    public async Task<ActionResult<InviteCreatedDto>> Invite(Guid id, InviteAdminRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.InviteAsync(id, request, ct));
}

/// <summary>Opened from an invite link by someone who has no account yet. The secret travels in the body, never in the address,
/// so it does not end up in server logs. Limited per address like sign-in.</summary>
[Route("api/v1/invites")]
[AllowAnonymous]
[EnableRateLimiting(AuthEndpoints.RateLimitPolicy)]
public sealed class InvitesController(PlatformService service) : ApiControllerBase
{
    [HttpPost("lookup")]
    public Task<InviteInfoDto> Lookup(InviteTokenRequest request, CancellationToken ct) => service.GetInviteAsync(request, ct);

    [HttpPost("accept")]
    public async Task<IActionResult> Accept(AcceptInviteRequest request, CancellationToken ct)
    {
        await service.AcceptAsync(request, ct);
        return NoContent();
    }
}
