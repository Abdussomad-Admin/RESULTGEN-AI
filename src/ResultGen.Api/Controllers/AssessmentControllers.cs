using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultGen.Api.Authorization;
using ResultGen.Core.Assessments;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Results;

namespace ResultGen.Api.Controllers;

[Route("api/v1/subjects/{subjectId:guid}/topics")]
public sealed class TopicsController(TopicService service) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<TopicDto>> List(Guid subjectId, CancellationToken ct) => service.ListAsync(subjectId, ct);

    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<ActionResult<TopicDto>> Create(Guid subjectId, SaveTopicRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(subjectId, request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<TopicDto> Update(Guid subjectId, Guid id, SaveTopicRequest request, CancellationToken ct) =>
        service.UpdateAsync(subjectId, id, request, ct);

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<IActionResult> Delete(Guid subjectId, Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(subjectId, id, ct);
        return NoContent();
    }
}

[Route("api/v1")]
public sealed class GradingController(GradingService service) : ApiControllerBase
{
    [HttpGet("assessment-components")]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<ComponentDto>> Components(CancellationToken ct) => service.ListComponentsAsync(ct);

    [HttpPut("assessment-components")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<IReadOnlyList<ComponentDto>> SaveComponents(SaveComponentsRequest request, CancellationToken ct) =>
        service.SaveComponentsAsync(request, ct);

    [HttpGet("grading-schemes")]
    [Authorize(Policy = Policies.SchoolMember)]
    public Task<IReadOnlyList<GradingSchemeDto>> Schemes(CancellationToken ct) => service.ListSchemesAsync(ct);

    [HttpPut("grading-schemes/{id:guid}/bands")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<GradingSchemeDto> SaveBands(Guid id, SaveBandsRequest request, CancellationToken ct) =>
        service.SaveBandsAsync(id, request, ct);
}

[Route("api/v1/assessments")]
public sealed class AssessmentsController(AssessmentService assessments, ScoreService scores, QuestionService questions, ReleaseService releases) : ApiControllerBase
{
    // Room for the 2 MB file plus the multipart envelope. Larger requests get 413 before any parsing.
    internal const long UploadLimit = Spreadsheet.MaxBytes + 64 * 1024;

    [HttpGet]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<IReadOnlyList<AssessmentSummaryDto>> List(
        [FromQuery] Guid? termId, [FromQuery] Guid? schoolClassId, [FromQuery] Guid? subjectId, CancellationToken ct) =>
        assessments.ListAsync(termId, schoolClassId, subjectId, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<AssessmentDetailDto> Get(Guid id, CancellationToken ct) => assessments.GetAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.ScoresEnter)]
    public async Task<ActionResult<AssessmentDetailDto>> Create(CreateAssessmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await assessments.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<AssessmentDetailDto> Update(Guid id, UpdateAssessmentRequest request, CancellationToken ct) =>
        assessments.UpdateAsync(id, request, ct);

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.ScoresEnter)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await assessments.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/lock")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<AssessmentDetailDto> Lock(Guid id, CancellationToken ct) => assessments.SetStatusAsync(id, Core.Assessments.AssessmentStatus.Locked, ct);

    [HttpPost("{id:guid}/unlock")]
    [HasPermission(Permissions.SchoolManage)]
    public Task<AssessmentDetailDto> Unlock(Guid id, CancellationToken ct) => assessments.SetStatusAsync(id, Core.Assessments.AssessmentStatus.Open, ct);

    /// <summary>Lets the students and their parents see their marks in this assessment, and tells them.</summary>
    [HttpPost("{id:guid}/release")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<AssessmentDetailDto> Release(Guid id, CancellationToken ct) => releases.ReleaseAsync(id, ct);

    [HttpDelete("{id:guid}/release")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<AssessmentDetailDto> TakeBack(Guid id, CancellationToken ct) => releases.TakeBackAsync(id, ct);

    [HttpGet("{id:guid}/scores")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<ScoreGridDto> Scores(Guid id, CancellationToken ct) => scores.GetGridAsync(id, ct);

    [HttpPut("{id:guid}/scores")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<ScoreGridDto> SaveScores(Guid id, SaveScoresRequest request, CancellationToken ct) => scores.SaveAsync(id, request, ct);

    [HttpGet("{id:guid}/import/template")]
    [HasPermission(Permissions.ScoresImport)]
    public async Task<IActionResult> Template(Guid id, [FromQuery] TemplateFormat? format, CancellationToken ct)
    {
        var file = await scores.TemplateAsync(id, format ?? TemplateFormat.Csv, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("{id:guid}/questions")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<QuestionSetDto> Questions(Guid id, CancellationToken ct) => questions.GetAsync(id, ct);

    /// <summary>Saves the whole list. Afterwards the marks grid and the import files have one column per question.</summary>
    [HttpPut("{id:guid}/questions")]
    [HasPermission(Permissions.ScoresEnter)]
    public Task<QuestionSetDto> SaveQuestions(Guid id, SaveQuestionsRequest request, CancellationToken ct) => questions.SaveAsync(id, request, ct);

    [HttpPost("{id:guid}/import/preview")]
    [HasPermission(Permissions.ScoresImport)]
    [RequestSizeLimit(UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit)]
    public async Task<ActionResult<ImportResultDto>> Preview(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await scores.PreviewAsync(id, new ImportFile(file.FileName, file.Length, stream), ct);
    }

    /// <summary>422 with the preview when the file has any error: nothing is saved.</summary>
    [HttpPost("{id:guid}/import/commit")]
    [HasPermission(Permissions.ScoresImport)]
    [RequestSizeLimit(UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit)]
    public async Task<ActionResult<ImportResultDto>> Commit(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var result = await scores.CommitAsync(id, new ImportFile(file.FileName, file.Length, stream), ct);
        return result.Saved ? result : UnprocessableEntity(result);
    }
}

[Route("api/v1/results")]
public sealed class ResultsController(ResultService service) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ResultsView)]
    public Task<IReadOnlyList<ResultSheetStatusDto>> List([FromQuery] Guid termId, CancellationToken ct) =>
        service.ListSheetsAsync(termId, ct);

    [HttpGet("my-children")]
    [HasPermission(Permissions.ResultsView)]
    public Task<IReadOnlyList<ChildResultsDto>> MyChildren(CancellationToken ct) => service.MyChildrenAsync(ct);

    [HttpGet("{termId:guid}/{schoolClassId:guid}")]
    [HasPermission(Permissions.ResultsView)]
    public Task<BroadsheetDto> Broadsheet(Guid termId, Guid schoolClassId, CancellationToken ct) =>
        service.GetBroadsheetAsync(termId, schoolClassId, ct);

    [HttpPost("{termId:guid}/{schoolClassId:guid}/publish")]
    [HasPermission(Permissions.ResultsPublish)]
    public Task<BroadsheetDto> Publish(Guid termId, Guid schoolClassId, CancellationToken ct) =>
        service.PublishAsync(termId, schoolClassId, ct);

    [HttpPost("{termId:guid}/{schoolClassId:guid}/unpublish")]
    [HasPermission(Permissions.ResultsPublish)]
    public Task<BroadsheetDto> Unpublish(Guid termId, Guid schoolClassId, CancellationToken ct) =>
        service.UnpublishAsync(termId, schoolClassId, ct);
}

[Route("api/v1/report-cards")]
public sealed class ReportCardsController(ReportCardService service) : ApiControllerBase
{
    [HttpGet("{termId:guid}/{studentId:guid}.pdf")]
    [HasPermission(Permissions.ReportCardsDownload)]
    [Produces("application/pdf")]
    public async Task<IActionResult> Download(Guid termId, Guid studentId, CancellationToken ct)
    {
        var (fileName, pdf) = await service.RenderAsync(termId, studentId, ct);
        return File(pdf, "application/pdf", fileName);
    }
}
