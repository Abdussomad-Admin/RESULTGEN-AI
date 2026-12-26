using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Students;

namespace ResultGen.Api.Controllers;

[Route("api/v1/students")]
public sealed class StudentsController(StudentService service, UserService users, StudentImportService imports, ResultGen.Core.Platform.PlatformService links, ResultGen.Core.Insights.StudentProgressService progress, IConfiguration configuration) : ApiControllerBase
{
    /// <summary>Students the caller may see: whole school (admin), assigned classes (teacher), own children (parent).</summary>
    [HttpGet]
    [HasPermission(Permissions.StudentsView)]
    public Task<PagedResult<StudentDto>> List(
        [FromQuery] string? search, [FromQuery] Guid? schoolClassId, [FromQuery] int? page, [FromQuery] int? pageSize,
        CancellationToken ct) =>
        service.ListAsync(new StudentQuery(search, schoolClassId, page, pageSize), ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.StudentsView)]
    public Task<StudentDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    /// <summary>Marks over every term and session. Teachers: subjects they teach the student. Parents: their own child, published terms only.</summary>
    [HttpGet("{id:guid}/progress")]
    [HasPermission(Permissions.ResultsView)]
    public Task<ResultGen.Core.Insights.StudentProgressDto> Progress(Guid id, CancellationToken ct) => progress.StudentAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<ActionResult<StudentDto>> Create(CreateStudentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.StudentsManage)]
    public Task<StudentDto> Update(Guid id, UpdateStudentRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);

    [HttpGet("import/template")]
    [HasPermission(Permissions.StudentsManage)]
    public IActionResult ImportTemplate([FromQuery] TemplateFormat? format)
    {
        var file = imports.Template(format ?? TemplateFormat.Xlsx);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost("import/preview")]
    [HasPermission(Permissions.StudentsManage)]
    [RequestSizeLimit(AssessmentsController.UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = AssessmentsController.UploadLimit)]
    public async Task<StudentImportResultDto> PreviewImport(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await imports.PreviewAsync(new ImportFile(file.FileName, file.Length, stream), ct);
    }

    /// <summary>422 with the preview when the file has any error: nothing is saved.</summary>
    [HttpPost("import/commit")]
    [HasPermission(Permissions.StudentsManage)]
    [RequestSizeLimit(AssessmentsController.UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = AssessmentsController.UploadLimit)]
    public async Task<ActionResult<StudentImportResultDto>> CommitImport(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var result = await imports.CommitAsync(new ImportFile(file.FileName, file.Length, stream), ct);
        return result.Saved ? result : UnprocessableEntity(result);
    }

    /// <summary>Gives the student their own login. They see only their own published results and approved learning paths.</summary>
    [HttpPost("{id:guid}/login")]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<IActionResult> CreateLogin(Guid id, CreateStudentLoginRequest request, CancellationToken ct)
    {
        await users.CreateStudentLoginAsync(id, request, ct);
        return NoContent();
    }

    /// <summary>A one-time link, valid for 24 hours, with which the student sets a new password (ADR-0020).</summary>
    [HttpPost("{id:guid}/login/password-link")]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<ActionResult<ResultGen.Core.Platform.InviteCreatedDto>> PasswordLink(Guid id, CancellationToken ct)
    {
        if (configuration.GetValue("Demo:SharedAccounts", false)) throw new ConflictException("The demo accounts are shared, so their passwords cannot be reset.");
        return StatusCode(StatusCodes.Status201Created, await links.CreateStudentResetLinkAsync(id, ct));
    }

    [HttpDelete("{id:guid}/login")]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<IActionResult> RemoveLogin(Guid id, CancellationToken ct)
    {
        await users.RemoveStudentLoginAsync(id, ct);
        return NoContent();
    }
}

[Route("api/v1/enrollments")]
public sealed class EnrollmentsController(EnrollmentService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.StudentsView)]
    public Task<IReadOnlyList<EnrollmentDto>> List(
        [FromQuery] Guid? academicSessionId, [FromQuery] Guid? schoolClassId, CancellationToken ct) =>
        service.ListAsync(academicSessionId, schoolClassId, ct);

    /// <summary>Enrols a student for a session, or moves them to another class in that session.</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentsManage)]
    public Task<EnrollmentDto> Enroll(EnrollStudentRequest request, CancellationToken ct) => service.EnrollAsync(request, ct);
}

[Route("api/v1/parent-links")]
public sealed class ParentLinksController(ParentLinkService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.StudentsManage)]
    public Task<IReadOnlyList<ParentLinkDto>> List([FromQuery] Guid? studentId, [FromQuery] Guid? parentUserId, CancellationToken ct) =>
        service.ListAsync(studentId, parentUserId, ct);

    [HttpPost]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<ActionResult<ParentLinkDto>> Create(CreateParentLinkRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.StudentsManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
