using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Academic;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>Excel imports and question-by-question marks, in a small school of their own (so no other test's numbers change).</summary>
[Collection(PostgresCollection.Name)]
public sealed class QuestionAndImportTests(PostgresApiFixture fixture)
{
    [PostgresFact]
    public async Task Students_and_question_marks_come_from_excel_and_totals_topics_and_results_agree()
    {
        var school = await NewSchoolAsync();
        var admin = school.Admin;

        // A list with one bad row saves nothing; the corrected list saves everyone.
        const string list = "/api/v1/students/import";
        var bad = Excel(["AdmissionNumber", "FirstName", "LastName", "Gender", "Class"], ["Q/1", "Ada", "Obi", "F", "JSS 1A"], ["Q/2", "Musa", "Bello", "?", "JSS 1A"]);
        Assert.Equal(1, (int)(await JsonAsync(await UploadAsync(admin, $"{list}/preview", bad)))["preview"]!["errorCount"]!);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UploadAsync(admin, $"{list}/commit", bad)).StatusCode);
        Assert.Equal(0, (await admin.GetFromJsonAsync<PagedBody<StudentBody>>("/api/v1/students"))!.TotalCount);
        var good = Excel(["AdmissionNumber", "FirstName", "LastName", "Gender", "Class"], ["Q/1", "Ada", "Obi", "F", "JSS 1A"], ["Q/2", "Musa", "Bello", "M", "JSS 1A"]);
        Assert.Equal(2, (int)(await JsonAsync(await UploadAsync(admin, $"{list}/commit", good)))["studentsAdded"]!);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UploadAsync(admin, $"{list}/commit", good)).StatusCode); // already there

        // CA /40 marked by question: Algebra 10 + 15, Number 10, and one question without a topic.
        var ca = await CreateAsync(school, "CA", 40);
        var questions = $"/api/v1/assessments/{ca}/questions";
        object Q(decimal max, Guid? topic, string? text = null) => new { maxMark = max, topicId = topic, text };
        var short35 = await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(10, school.Algebra), Q(25, null) } });
        Assert.Equal(HttpStatusCode.BadRequest, short35.StatusCode);
        Assert.Contains("add up to 40", await short35.Content.ReadAsStringAsync());
        var foreignTopic = await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(40, Guid.NewGuid()) } });
        Assert.Equal(HttpStatusCode.BadRequest, foreignTopic.StatusCode);
        var set = await JsonAsync(await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(10, school.Algebra), Q(10, school.Number), Q(15, school.Algebra), Q(5, null, "Ada has 3 mangoes") } }));
        Assert.Equal([1, 2, 3, 4], set["questions"]!.AsArray().Select(q => (int)q!["number"]!));

        // The Excel template has one column per question. Musa leaves Q3 blank.
        var template = await admin.GetByteArrayAsync($"/api/v1/assessments/{ca}/import/template?format=Xlsx");
        var filled = Fill(template, ("Q/1", [6, 9.5, 12, 5]), ("Q/2", [4, 10, null, 5]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UploadAsync(admin, $"/api/v1/assessments/{ca}/import/commit", Fill(template, ("Q/1", [11, 0, 0, 0])))).StatusCode);
        var saved = await JsonAsync(await UploadAsync(admin, $"/api/v1/assessments/{ca}/import/commit", filled));
        Assert.Equal((true, 7), ((bool)saved["saved"]!, (int)saved["scoresSaved"]!));

        // The term result adds the same marks: 6 + 9.5 + 12 + 5 = 32.5. A blank question leaves the CA incomplete.
        var exam = await CreateAsync(school, "EXAM", 60);
        var examGrid = await JsonAsync(await admin.GetAsync($"/api/v1/assessments/{exam}/scores"));
        Assert.False((bool)examGrid["byQuestion"]!);
        var ada = (Guid)examGrid["students"]!.AsArray().Single(s => (string?)s!["admissionNumber"] == "Q/1")!["studentId"]!;
        var musa = (Guid)examGrid["students"]!.AsArray().Single(s => (string?)s!["admissionNumber"] == "Q/2")!["studentId"]!;
        var section = (Guid)examGrid["assessment"]!["sections"]![0]!["id"]!;
        (await admin.PutAsJsonAsync($"/api/v1/assessments/{exam}/scores", new { scores = new[] { new { studentId = ada, sectionId = section, score = 50 }, new { studentId = musa, sectionId = section, score = 40 } } })).EnsureSuccessStatusCode();
        async Task<JsonNode> ResultAsync(Guid student) =>
            (await JsonAsync(await admin.GetAsync($"/api/v1/results/{school.Term}/{school.Class}")))["students"]!.AsArray().Single(s => (Guid)s!["studentId"]! == student)!["subjects"]![0]!;
        Assert.Equal((32.5m, 82.5m), ((decimal)(await ResultAsync(ada))["componentScores"]![0]!, (decimal)(await ResultAsync(ada))["total"]!));
        Assert.True((bool)(await ResultAsync(musa))["isIncomplete"]!);

        // Mastery uses the question marks, also Musa's answered Algebra question (4 of 10); the blank is not a 0.
        async Task<JsonNode> TopicAsync(Guid student, string name) => (await JsonAsync(await admin.GetAsync($"/api/v1/insights/students/{school.Term}/{student}")))
            ["subjects"]![0]!["topics"]!.AsArray().Single(t => (string?)t!["name"] == name)!;
        var algebra = await TopicAsync(ada, "Algebra");
        Assert.Equal((18m, 25m, 72m, 2), ((decimal)algebra["earned"]!, (decimal)algebra["available"]!, (decimal)algebra["percent"]!, (int)algebra["questionCount"]!));
        Assert.Equal((4m, 10m), ((decimal)(await TopicAsync(musa, "Algebra"))["earned"]!, (decimal)(await TopicAsync(musa, "Algebra"))["available"]!));

        // Entering the missing mark in the grid completes the result: 4 + 10 + 7.5 + 5 = 26.5.
        var grid = await JsonAsync(await admin.GetAsync($"/api/v1/assessments/{ca}/scores"));
        Assert.True((bool)grid["byQuestion"]!);
        Assert.Equal("Q3", (string?)grid["assessment"]!["sections"]![2]!["label"]);
        var q3 = (Guid)grid["assessment"]!["sections"]![2]!["id"]!;
        (await admin.PutAsJsonAsync($"/api/v1/assessments/{ca}/scores", new { scores = new[] { new { studentId = musa, sectionId = q3, score = 7.5 } } })).EnsureSuccessStatusCode();
        Assert.Equal(66.5m, (decimal)(await ResultAsync(musa))["total"]!);

        // Topics can still change after marking; totals stay the same and mastery follows. The marks per question cannot.
        var remap = await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(10, school.Algebra), Q(10, school.Number), Q(15, school.Number), Q(5, null, "Ada has 3 mangoes") } });
        Assert.Equal(HttpStatusCode.OK, remap.StatusCode);
        Assert.Equal(82.5m, (decimal)(await ResultAsync(ada))["total"]!);
        Assert.Equal((21.5m, 25m), ((decimal)(await TopicAsync(ada, "Number"))["earned"]!, (decimal)(await TopicAsync(ada, "Number"))["available"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(40, school.Algebra) } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/v1/assessments/{exam}/questions", new { questions = new[] { Q(60, null) } })).StatusCode); // section scores exist
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/v1/assessments/{ca}")).StatusCode);

        // The topic agent suggests, a person accepts. The question naming a student never leaves the school.
        fixture.Factory.FakeAi.Reset();
        string? prompt = null;
        fixture.Factory.FakeAi.Agent(PromptLibrary.AssessmentIntelligenceV2, (p, _) =>
        {
            prompt = p;
            var code = JsonNode.Parse(p[p.IndexOf('{')..(p.LastIndexOf('}') + 1)])!["assessments"]!.AsArray().SelectMany(a => a!["sections"]!.AsArray())
                .First(s => s!["topic"] is null && (decimal)s["maxScore"]! == 5)!["section"]!.ToString();
            return Task.FromResult(JsonSerializer.Serialize(new AssessmentAdvice("One question has no topic.", [new TopicSuggestion(code, "Number", "It has the same marks as a Number part.")], "The question was not seen."), InterventionEvidence.Json));
        });
        var started = await JsonAsync(await admin.PostAsJsonAsync("/api/v1/ai/orchestration/runs", new { workflow = "TopicCheck", termId = school.Term, schoolClassId = school.Class, subjectId = school.Subject }));
        var runUrl = $"/api/v1/ai/orchestration/runs/{started["info"]!["id"]}";
        var run = await JsonAsync(await admin.GetAsync(runUrl));
        for (var i = 0; i < 200 && (string?)run["info"]!["status"] is "Queued" or "Running"; i++)
        {
            await Task.Delay(100);
            run = await JsonAsync(await admin.GetAsync(runUrl));
        }

        Assert.True((string?)run["info"]!["status"] == "Succeeded", run.ToJsonString());
        Assert.DoesNotContain("mangoes", prompt);
        var suggestion = run["steps"]![0]!["output"]!["suggestions"]![0]!;
        Assert.Null((await JsonAsync(await admin.GetAsync(questions)))["questions"]![3]!["topicId"]);
        (await admin.PostAsJsonAsync($"{runUrl}/topic-suggestions", new { section = (string?)suggestion["section"], topic = "Number" })).EnsureSuccessStatusCode();
        var mapped = (await JsonAsync(await admin.GetAsync(questions)))["questions"]![3]!;
        Assert.Equal(("Number", "AcceptedSuggestion"), ((string?)mapped["topicName"], (string?)mapped["source"]));
        Assert.Equal((26.5m, 30m), ((decimal)(await TopicAsync(ada, "Number"))["earned"]!, (decimal)(await TopicAsync(ada, "Number"))["available"]!));
        Assert.Equal(82.5m, (decimal)(await ResultAsync(ada))["total"]!);

        // Published: marks and questions are frozen.
        (await admin.PostAsync($"/api/v1/results/{school.Term}/{school.Class}/publish", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/v1/assessments/{ca}/scores", new { scores = new[] { new { studentId = musa, sectionId = q3, score = 1 } } })).StatusCode);
        Assert.False((bool)(await JsonAsync(await admin.GetAsync(questions)))["canEdit"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(questions, new { questions = new[] { Q(40, null) } })).StatusCode);
    }

    [PostgresFact]
    public async Task Only_admins_import_students_and_only_the_subject_teacher_edits_questions()
    {
        var teacher2 = await fixture.SignInAsync(DevelopmentSeeder.Greenfield.TeacherEmail(2)); // does not teach Basic Science
        var file = Excel(["AdmissionNumber", "FirstName", "LastName", "Gender"], ["Z/1", "Ada", "Obi", "F"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(teacher2, "/api/v1/students/import/commit", file)).StatusCode);

        var teacher1 = await fixture.SignInAsync(DevelopmentSeeder.Greenfield.TeacherEmail(1));
        var check = (await teacher1.GetFromJsonAsync<JsonArray>("/api/v1/assessments"))!.Single(a => (int)a!["questionCount"]! > 0)!;
        var set = await JsonAsync(await teacher1.GetAsync($"/api/v1/assessments/{check["id"]}/questions"));
        Assert.Equal(10, set["questions"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.PutAsJsonAsync($"/api/v1/assessments/{check["id"]}/questions", new { questions = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher2.GetAsync($"/api/v1/assessments/{check["id"]}/questions")).StatusCode);
    }

    // ---- helpers ----

    private sealed record SmallSchool(HttpClient Admin, Guid Term, Guid Class, Guid Subject, Guid Algebra, Guid Number);

    private async Task<SmallSchool> NewSchoolAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var school = new School { Name = $"Question School {tag}", Slug = $"question-{tag}" };
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(school.Id, null, SchoolRole.SchoolAdmin);

        var session = new AcademicSession { Name = "2026/2027", StartDate = new(2026, 9, 14), EndDate = new(2027, 7, 23), IsCurrent = true };
        var term = new Term { AcademicSessionId = session.Id, Name = TermName.First, IsCurrent = true };
        var schoolClass = new SchoolClass { Name = "JSS 1A", Level = "JSS 1" };
        var subject = new Subject { Name = "Mathematics", Code = "MTH" };
        Topic algebra = new() { SubjectId = subject.Id, Name = "Algebra" }, number = new() { SubjectId = subject.Id, Name = "Number", Order = 1 };
        db.AddRange(session, term, schoolClass, subject, algebra, number,
            new AssessmentComponent { Code = "CA", Name = "CA", MaxScore = 40 }, new AssessmentComponent { Code = "EXAM", Name = "Exam", MaxScore = 60, Order = 1 });
        var scheme = new GradingScheme { Name = "Default", IsDefault = true };
        db.Add(scheme);
        db.AddRange(GradingService.DefaultBands.Select(b => new GradeBand { GradingSchemeId = scheme.Id, MinScore = b.MinScore, Grade = b.Grade, Remark = b.Remark }));

        var email = $"admin@{tag}.demo";
        var user = new AppUser { UserName = email, Email = email, FullName = "Test Admin" };
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().CreateAsync(user, ApiFactory.SeedPassword)).Succeeded);
        db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = SchoolRole.SchoolAdmin });
        await db.SaveChangesAsync();
        return new SmallSchool(await fixture.SignInAsync(email), term.Id, schoolClass.Id, subject.Id, algebra.Id, number.Id);
    }

    private static async Task<Guid> CreateAsync(SmallSchool school, string component, decimal max)
    {
        var componentId = (await school.Admin.GetFromJsonAsync<JsonArray>("/api/v1/assessment-components"))!.Single(c => (string?)c!["code"] == component)!["id"]!;
        var created = await JsonAsync(await school.Admin.PostAsJsonAsync("/api/v1/assessments", new
        {
            termId = school.Term, schoolClassId = school.Class, subjectId = school.Subject, kind = "TermComponent", componentId = (Guid)componentId,
            title = component, maxScore = max, sections = new[] { new { topicId = (Guid?)null, maxScore = max } },
        }));
        return (Guid)created["assessment"]!["id"]!;
    }

    private static async Task<JsonNode> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string url, byte[] content) =>
        client.PostAsync(url, new MultipartFormDataContent { { new ByteArrayContent(content), "file", "file.xlsx" } });

    private static byte[] Excel(params string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sheet1");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++) sheet.Cell(r + 1, c + 1).Value = rows[r][c];
        return Bytes(workbook);
    }

    private static byte[] Fill(byte[] template, params (string Admission, double?[] Marks)[] students)
    {
        using var workbook = new XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheets.First();
        foreach (var (admission, marks) in students)
        {
            var row = sheet.RowsUsed().Single(r => r.Cell(1).GetString() == admission);
            for (var i = 0; i < marks.Length; i++) row.Cell(i + 3).Value = marks[i] is { } mark ? mark : Blank.Value;
        }

        return Bytes(workbook);
    }

    private static byte[] Bytes(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
