using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Academic;
using ResultGen.Core.Identity;

namespace ResultGen.Api.Controllers;

[Route("api/v1/sessions")]
public sealed class SessionsController(AcademicSessionService service) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<AcademicSessionDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<ActionResult<AcademicSessionDto>> Create(SaveAcademicSessionRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<AcademicSessionDto> Update(Guid id, SaveAcademicSessionRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);

    [HttpPost("{id:guid}/set-current")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<AcademicSessionDto> SetCurrent(Guid id, CancellationToken ct) => service.SetCurrentAsync(id, ct);
}

[Route("api/v1/terms")]
public sealed class TermsController(AcademicSessionService service) : ApiControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<ActionResult<TermDto>> Create(CreateTermRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateTermAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<TermDto> Update(Guid id, UpdateTermRequest request, CancellationToken ct) =>
        service.UpdateTermAsync(id, request, ct);

    [HttpPost("{id:guid}/set-current")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<TermDto> SetCurrent(Guid id, CancellationToken ct) => service.SetCurrentTermAsync(id, ct);
}

[Route("api/v1/classes")]
public sealed class ClassesController(SchoolClassService service) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<SchoolClassDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<ActionResult<SchoolClassDto>> Create(SaveSchoolClassRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<SchoolClassDto> Update(Guid id, SaveSchoolClassRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);
}

[Route("api/v1/subjects")]
public sealed class SubjectsController(SubjectService service) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<SubjectDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<ActionResult<SubjectDto>> Create(SaveSubjectRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<SubjectDto> Update(Guid id, SaveSubjectRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);
}

[Route("api/v1/teacher-assignments")]
public sealed class TeacherAssignmentsController(TeacherAssignmentService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.TeachersManage)]
    public Task<IReadOnlyList<TeacherAssignmentDto>> List(
        [FromQuery] Guid? academicSessionId, [FromQuery] Guid? teacherUserId, CancellationToken ct) =>
        service.ListAsync(academicSessionId, teacherUserId, ct);

    [HttpPost]
    [HasPermission(Permissions.TeachersManage)]
    public async Task<ActionResult<TeacherAssignmentDto>> Create(CreateTeacherAssignmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.TeachersManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
