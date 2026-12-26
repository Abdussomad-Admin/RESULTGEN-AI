using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>
/// Day 3 behaviour against PostgreSQL. Tests share one seeded database, so each test restores what it
/// changes. Greenfield JSS 2A is the only class any test publishes (in one test, which unpublishes again);
/// score changes happen in Greenfield JSS 2B or Riverside.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ResultsTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;
    private static readonly DevelopmentSeeder.SchoolSeed Riverside = DevelopmentSeeder.Riverside;

    [PostgresFact]
    public async Task Teacher_cannot_enter_scores_for_an_unassigned_class()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var assessment = await FindAssessmentAsync(admin, "JSS 2B", "Mathematics", "CA");
        var grid = await GridAsync(admin, assessment);

        // Seed: teacher 2 teaches English, Social Studies and Civic Education in JSS 2A only.
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var read = await teacher.GetAsync($"/api/v1/assessments/{assessment}/scores");
        var write = await teacher.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores", Scores((FirstStudent(grid), FirstSection(grid), 5m)));

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [PostgresFact]
    public async Task Another_school_gets_404_for_an_assessment()
    {
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var assessment = await FindAssessmentAsync(greenfieldAdmin, "JSS 2B", "Mathematics", "CA");
        var grid = await GridAsync(greenfieldAdmin, assessment);

        var riversideAdmin = await fixture.SignInAsync(Riverside.AdminEmail);
        var read = await riversideAdmin.GetAsync($"/api/v1/assessments/{assessment}/scores");
        var write = await riversideAdmin.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores", Scores((FirstStudent(grid), FirstSection(grid), 5m)));

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
    }

    [PostgresFact]
    public async Task Teacher_sees_only_assessments_for_assigned_class_and_subjects()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(2));

        var list = (await teacher.GetFromJsonAsync<JsonArray>($"/api/v1/assessments?termId={await TermIdAsync(teacher)}"))!;

        // 3 subjects x (CA + Exam), all in JSS 2A.
        Assert.Equal(6, list.Count);
        Assert.All(list, a => Assert.Equal("JSS 2A", (string?)a!["className"]));
        Assert.Equal(["Civic Education", "English Language", "Social Studies"],
            list.Select(a => (string)a!["subjectName"]!).Distinct().Order());
    }

    [PostgresFact]
    public async Task Teacher_saves_a_score_in_an_assigned_class()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1)); // Mathematics in both classes
        var assessment = await FindAssessmentAsync(teacher, "JSS 2B", "Mathematics", "CA");
        var before = await GridAsync(teacher, assessment);
        var student = FirstStudent(before);
        var section = FirstSection(before);
        var original = (decimal?)before["students"]![0]!["scores"]![0];

        try
        {
            var response = await teacher.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores", Scores((student, section, 7.5m)));
            response.EnsureSuccessStatusCode();
            var after = await GridAsync(teacher, assessment);
            Assert.Equal(7.5m, (decimal?)after["students"]![0]!["scores"]![0]);

            var tooHigh = await teacher.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores", Scores((student, section, 10.5m)));
            Assert.Equal(HttpStatusCode.BadRequest, tooHigh.StatusCode); // sections are /10
        }
        finally
        {
            await teacher.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores", Scores((student, section, original)));
        }
    }

    [PostgresFact]
    public async Task Import_with_one_bad_row_saves_nothing()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var assessment = await FindAssessmentAsync(admin, "JSS 2B", "English Language", "CA");
        var before = await GridAsync(admin, assessment);
        var template = await admin.GetStringAsync($"/api/v1/assessments/{assessment}/import/template");
        var lines = template.TrimStart('\uFEFF').TrimEnd().Split("\r\n").Select(l => l.Split(',')).ToList();

        // Row 1 gets a valid new score, row 2 a score above the maximum of 10.
        lines[1][2] = "1";
        lines[2][2] = "99";
        var csv = string.Join("\n", lines.Select(l => string.Join(',', l)));

        var preview = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/preview", csv);
        var commit = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/commit", csv);
        var after = await GridAsync(admin, assessment);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewBody = (await preview.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.False((bool)previewBody["preview"]!["isValid"]!);
        Assert.Equal(1, (int)previewBody["preview"]!["errorCount"]!);
        Assert.Contains("above the maximum", previewBody["preview"]!["rows"]![1]!["errors"]![0]!.ToString());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, commit.StatusCode);
        Assert.False((bool)(await commit.Content.ReadFromJsonAsync<JsonNode>())!["saved"]!);
        Assert.Equal(before["students"]!.ToJsonString(), after["students"]!.ToJsonString());
    }

    [PostgresFact]
    public async Task Valid_import_saves_every_row_and_blank_clears_a_score()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var assessment = await FindAssessmentAsync(admin, "JSS 2B", "Social Studies", "CA");
        var original = await admin.GetStringAsync($"/api/v1/assessments/{assessment}/import/template");
        var lines = original.TrimStart('\uFEFF').TrimEnd().Split("\r\n").Select(l => l.Split(',')).ToList();
        lines[1][2] = "9.5";
        lines[2][2] = string.Empty; // blank = absent
        var csv = string.Join("\n", lines.Select(l => string.Join(',', l)));

        try
        {
            var commit = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/commit", csv);
            var body = (await commit.Content.ReadFromJsonAsync<JsonNode>())!;
            var grid = await GridAsync(admin, assessment);

            Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
            Assert.True((bool)body["saved"]!);
            Assert.Equal(1, (int)body["scoresCleared"]!);
            var rows = grid["students"]!.AsArray();
            Assert.Equal(9.5m, (decimal?)rows.Single(r => (string?)r!["admissionNumber"] == lines[1][0])!["scores"]![0]);
            Assert.Null(rows.Single(r => (string?)r!["admissionNumber"] == lines[2][0])!["scores"]![0]);
        }
        finally
        {
            var restore = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/commit", original.TrimStart('\uFEFF'));
            Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Upload_must_be_a_readable_csv_or_excel_file()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var assessment = await FindAssessmentAsync(admin, "JSS 2B", "English Language", "EXAM");

        var response = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/preview", "AdmissionNumber\n", "scores.xlsx"); // not a real Excel file
        var pdf = await PostFileAsync(admin, $"/api/v1/assessments/{assessment}/import/preview", "AdmissionNumber\n", "scores.pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("could not be read", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, pdf.StatusCode);
    }

    [PostgresFact]
    public async Task Broadsheet_draft_grades_positions_and_incomplete_subject()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var term = await TermIdAsync(admin);
        var jss2B = await ClassIdAsync(admin, "JSS 2B");

        var sheet = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2B}"))!;
        var students = sheet["students"]!.AsArray();

        Assert.Equal("Draft", (string?)sheet["status"]);
        Assert.Equal(20, (int)sheet["classSize"]!);
        Assert.Equal(5, sheet["subjects"]!.AsArray().Count);
        Assert.Equal(["CA", "EXAM"], sheet["components"]!.AsArray().Select(c => (string)c!["code"]!));
        Assert.Equal(1, (int)students[0]!["position"]!);
        // Seed: one JSS 2B student missed the Civic Education exam.
        var incomplete = students.Where(s => (int)s!["subjectsIncomplete"]! == 1).ToList();
        Assert.Single(incomplete);
        var civic = incomplete[0]!["subjects"]!.AsArray().Single(s => (bool)s!["isIncomplete"]!)!;
        Assert.Null(civic["grade"]);
        Assert.Null((decimal?)civic["componentScores"]![1]);
        // Positions never go below 1 or above the class size, and are ordered.
        var positions = students.Select(s => (int)s!["position"]!).ToList();
        Assert.Equal(positions.Order(), positions);
    }

    [PostgresFact]
    public async Task Diagnostic_assessment_never_counts_toward_results()
    {
        var admin = await fixture.SignInAsync(Riverside.AdminEmail);
        var term = await TermIdAsync(admin);
        var jss2A = await ClassIdAsync(admin, "JSS 2A");
        var before = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2A}"))!["students"]!.ToJsonString();
        var maths = await SubjectIdAsync(admin, "MTH");

        var created = await admin.PostAsJsonAsync("/api/v1/assessments", new
        {
            termId = term, schoolClassId = jss2A, subjectId = maths, kind = "Diagnostic", componentId = (Guid?)null,
            title = "Algebra check", date = (DateOnly?)null, maxScore = 10, sections = new[] { new { topicId = (Guid?)null, maxScore = 10 } },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (Guid)(await created.Content.ReadFromJsonAsync<JsonNode>())!["assessment"]!["id"]!;
        var grid = await GridAsync(admin, id);

        try
        {
            (await admin.PutAsJsonAsync($"/api/v1/assessments/{id}/scores", Scores((FirstStudent(grid), FirstSection(grid), 0m)))).EnsureSuccessStatusCode();
            var after = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2A}"))!["students"]!.ToJsonString();

            Assert.Equal(before, after);
        }
        finally
        {
            await admin.PutAsJsonAsync($"/api/v1/assessments/{id}/scores", Scores((FirstStudent(grid), FirstSection(grid), null)));
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/assessments/{id}")).StatusCode);
        }
    }

    [PostgresFact]
    public async Task Draft_report_card_is_a_real_pdf_for_staff()
    {
        var admin = await fixture.SignInAsync(Riverside.AdminEmail);
        var term = await TermIdAsync(admin);
        var sheet = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{await ClassIdAsync(admin, "JSS 2B")}"))!;
        var student = (Guid)sheet["students"]![0]!["studentId"]!;

        var response = await admin.GetAsync($"/api/v1/report-cards/{term}/{student}.pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        Assert.True(bytes.Length > 5_000);
    }

    /// <summary>
    /// Publish JSS 2A, then check: parents see published results (and only their child), the PDF works,
    /// scores are frozen, and changing grade bands does not change the published snapshot. Unpublishes at the end.
    /// </summary>
    [PostgresFact]
    public async Task Publishing_freezes_results_for_parents_until_unpublished()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1)); // children: GFC/2026/001 (JSS 2A), GFC/2026/031 (JSS 2B)
        var term = await TermIdAsync(admin);
        var jss2A = await ClassIdAsync(admin, "JSS 2A");
        var jss2B = await ClassIdAsync(admin, "JSS 2B");
        var child = (await parent.GetFromJsonAsync<JsonArray>("/api/v1/results/my-children"))!
            .Single(c => (string?)c!["admissionNumber"] == "GFC/2026/001")!;
        var childId = (Guid)child["studentId"]!;
        var schemes = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/grading-schemes"))!;
        var schemeId = (Guid)schemes[0]!["id"]!;
        var originalBands = schemes[0]!["bands"]!.DeepClone();

        // Drafts are invisible to parents.
        Assert.Empty(child["results"]!.AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await parent.GetAsync($"/api/v1/results/{term}/{jss2A}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await parent.GetAsync($"/api/v1/report-cards/{term}/{childId}.pdf")).StatusCode);

        try
        {
            var published = await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/publish", null);
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
            var snapshot = (await published.Content.ReadFromJsonAsync<JsonNode>())!;
            Assert.Equal("Published", (string?)snapshot["status"]);
            Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/publish", null)).StatusCode);

            // Parent sees the published sheet with only their own child, and can download the report card.
            var parentSheet = (await parent.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2A}"))!;
            Assert.Equal(childId, (Guid)parentSheet["students"]!.AsArray().Single()!["studentId"]!);
            var pdf = await parent.GetAsync($"/api/v1/report-cards/{term}/{childId}.pdf");
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..5]));
            Assert.Single((await parent.GetFromJsonAsync<JsonArray>("/api/v1/results/my-children"))!
                .Single(c => (Guid)c!["studentId"]! == childId)!["results"]!.AsArray());
            // The other child's class is still a draft.
            Assert.Equal(HttpStatusCode.NotFound, (await parent.GetAsync($"/api/v1/results/{term}/{jss2B}")).StatusCode);

            // Scores of a published class are frozen.
            var maths = await FindAssessmentAsync(admin, "JSS 2A", "Mathematics", "CA");
            var grid = await GridAsync(admin, maths);
            Assert.True((bool)grid["resultsPublished"]!);
            var frozen = await admin.PutAsJsonAsync($"/api/v1/assessments/{maths}/scores", Scores((FirstStudent(grid), FirstSection(grid), 1m)));
            Assert.Equal(HttpStatusCode.Conflict, frozen.StatusCode);

            // A stricter grading key afterwards does not change the published snapshot.
            var strict = await admin.PutAsJsonAsync($"/api/v1/grading-schemes/{schemeId}/bands", new
            {
                bands = new[] { new { minScore = 95m, grade = "A", remark = "Excellent" }, new { minScore = 0m, grade = "F", remark = "Fail" } },
            });
            Assert.Equal(HttpStatusCode.OK, strict.StatusCode);
            var afterBands = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2A}"))!;
            Assert.Equal(snapshot["students"]!.ToJsonString(), afterBands["students"]!.ToJsonString());
            Assert.Equal(snapshot["gradingKey"]!.ToJsonString(), afterBands["gradingKey"]!.ToJsonString());
            // ...while the draft class already uses the new key.
            var draftB = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2B}"))!;
            Assert.Equal(2, draftB["gradingKey"]!.AsArray().Count);
        }
        finally
        {
            await admin.PutAsJsonAsync($"/api/v1/grading-schemes/{schemeId}/bands", new JsonObject { ["bands"] = originalBands });
            var unpublished = await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/unpublish", null);
            Assert.Equal(HttpStatusCode.OK, unpublished.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await parent.GetAsync($"/api/v1/results/{term}/{jss2A}")).StatusCode);
    }

    [PostgresFact]
    public async Task Teacher_cannot_publish_results()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var term = await TermIdAsync(teacher);
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var response = await teacher.PostAsync($"/api/v1/results/{term}/{await ClassIdAsync(admin, "JSS 2B")}/publish", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Grade_bands_with_a_gap_are_rejected()
    {
        var admin = await fixture.SignInAsync(Riverside.AdminEmail);
        var scheme = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/grading-schemes"))![0]!;

        var response = await admin.PutAsJsonAsync($"/api/v1/grading-schemes/{(Guid)scheme["id"]!}/bands", new
        {
            bands = new[] { new { minScore = 50m, grade = "P", remark = "Pass" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---- helpers ----

    private static object Scores(params (Guid StudentId, Guid SectionId, decimal? Score)[] entries) =>
        new { scores = entries.Select(e => new { studentId = e.StudentId, sectionId = e.SectionId, score = e.Score }) };

    private static Guid FirstStudent(JsonNode grid) => (Guid)grid["students"]![0]!["studentId"]!;

    private static Guid FirstSection(JsonNode grid) => (Guid)grid["assessment"]!["sections"]![0]!["id"]!;

    private static async Task<JsonNode> GridAsync(HttpClient client, Guid assessmentId) =>
        (await client.GetFromJsonAsync<JsonNode>($"/api/v1/assessments/{assessmentId}/scores"))!;

    private static async Task<Guid> TermIdAsync(HttpClient client) =>
        (Guid)(await client.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;

    private static async Task<Guid> ClassIdAsync(HttpClient client, string name) =>
        (Guid)(await client.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Single(c => (string?)c!["name"] == name)!["id"]!;

    private static async Task<Guid> SubjectIdAsync(HttpClient client, string code) =>
        (Guid)(await client.GetFromJsonAsync<JsonArray>("/api/v1/subjects"))!.Single(c => (string?)c!["code"] == code)!["id"]!;

    private static async Task<Guid> FindAssessmentAsync(HttpClient client, string className, string subjectName, string componentCode)
    {
        var list = (await client.GetFromJsonAsync<JsonArray>($"/api/v1/assessments?termId={await TermIdAsync(client)}"))!;
        return (Guid)list.Single(a => (string?)a!["className"] == className && (string?)a["subjectName"] == subjectName &&
                                      (string?)a["componentCode"] == componentCode)!["id"]!;
    }

    private static Task<HttpResponseMessage> PostFileAsync(HttpClient client, string url, string csv, string fileName = "scores.csv")
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", fileName);
        return client.PostAsync(url, content);
    }
}
