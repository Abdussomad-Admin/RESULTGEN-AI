using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Academic;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Platform;

namespace ResultGen.Api.Controllers;

/// <summary>Teacher and parent accounts. The service checks teachers.manage or students.manage by role.</summary>
[Route("api/v1/users")]
[Authorize(Policy = Policies.SchoolMember)]
public sealed class UsersController(UserService service, PlatformService links, IConfiguration configuration) : ApiControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<SchoolUserDto>> List([FromQuery] SchoolRole? role, CancellationToken ct) =>
        service.ListAsync(role, ct);

    [HttpPost]
    public async Task<ActionResult<SchoolUserDto>> Create(CreateSchoolUserRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    /// <summary>A one-time link, valid for 24 hours, with which this teacher, parent or student sets a new password (ADR-0020).</summary>
    [HttpPost("{id:guid}/password-link")]
    public async Task<ActionResult<InviteCreatedDto>> PasswordLink(Guid id, CancellationToken ct)
    {
        if (configuration.GetValue("Demo:SharedAccounts", false)) throw new ConflictException("The demo accounts are shared, so their passwords cannot be reset.");
        return StatusCode(StatusCodes.Status201Created, await links.CreateResetLinkAsync(id, ct));
    }
}

[Route("api/v1/me")]
public sealed class MeController(MeService me, TeacherAssignmentService assignments) : ApiControllerBase
{
    [HttpGet]
    public Task<MeDto> Get(CancellationToken ct) => me.GetAsync(ct);

    /// <summary>The signed-in teacher's classes and subjects in the current session.</summary>
    [HttpGet("assignments")]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<TeacherAssignmentDto>> MyAssignments(CancellationToken ct) => assignments.ListMineAsync(ct);
}

[Route("api/v1/audit-logs")]
public sealed class AuditLogsController(AuditService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.AuditView)]
    public Task<PagedResult<AuditLogDto>> List([FromQuery] AuditFilter filter, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        service.ListAsync(filter, page, pageSize, ct);

    [HttpGet("options")]
    [HasPermission(Permissions.AuditView)]
    public Task<AuditOptionsDto> Options(CancellationToken ct) => service.OptionsAsync(ct);
}
