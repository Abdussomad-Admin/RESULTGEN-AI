using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Infrastructure.Persistence;
using ResultGen.IntegrationTests.Infrastructure;
using static ResultGen.Infrastructure.Seeding.DevelopmentSeeder;

namespace ResultGen.IntegrationTests;

/// <summary>A printed score sheet, read by a scripted model, checked and approved by a teacher (ADR-0021).</summary>
[Collection(PostgresCollection.Name)]
public sealed class ScanTests(PostgresApiFixture fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private FakeAiModelProvider Ai => fixture.Factory.FakeAi;

    [PostgresFact]
    public async Task A_sheet_is_read_checked_and_only_then_saved()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var (id, section, students) = await NewQuizAsync(teacher);
        Ai.Reply(Reading((students[0].Admission, "", "7", 0.99), ("??", "Nobody Known", "5", 0.99), (students[1].Admission, "", "9", 0.4)));

        var scan = await WaitAsync(teacher, await UploadAsync(teacher, id));
        Assert.Equal("NeedsReview", (string?)scan["status"]);
        var rows = scan["rows"]!.AsArray();
        Assert.Equal(students[0].Id, (Guid)rows[0]!["studentId"]!);
        Assert.Null(rows[1]!["studentId"]);
        Assert.Contains("Hard to read", (string)rows[2]!["cells"]![0]!["issue"]!);

        // The picture was sent with the column heading. The class list was not.
        var sent = Ai.Calls[^1][1];
        Assert.Equal("image/png", Assert.Single(sent.Contents.OfType<DataContent>()).MediaType);
        Assert.Contains("(10)", sent.Text);
        Assert.DoesNotContain(students[0].Admission, sent.Text);
        Assert.DoesNotContain(students[0].Name.Split(' ')[0], sent.Text);

        // Nothing is saved yet. A mark above the maximum, or a student of another class, saves nothing either.
        var scanId = (Guid)scan["id"]!;
        Assert.Equal(0, await MarksAsync(teacher, id));
        Assert.Equal(HttpStatusCode.BadRequest, (await ApproveAsync(teacher, scanId, (students[0].Id, section, 11m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ApproveAsync(teacher, scanId, (Guid.NewGuid(), section, 5m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ApproveAsync(teacher, scanId, (students[0].Id, section, null))).StatusCode);
        Assert.Equal(0, await MarksAsync(teacher, id));
        Assert.Equal(Png, await teacher.GetByteArrayAsync($"/api/v1/scans/{scanId}/file"));

        (await ApproveAsync(teacher, scanId, (students[0].Id, section, 7m), (students[1].Id, section, 8m))).EnsureSuccessStatusCode();
        Assert.Equal(2, await MarksAsync(teacher, id));

        // Imported once. The picture and the reading are gone.
        Assert.Equal(HttpStatusCode.Conflict, (await ApproveAsync(teacher, scanId, (students[0].Id, section, 1m))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync($"/api/v1/scans/{scanId}/file")).StatusCode);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().ScannedSheets.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == scanId);
        Assert.Null(stored.Content);
        Assert.Null(stored.ReadingJson);
    }

    [PostgresFact]
    public async Task A_busy_model_can_be_tried_again_and_a_sheet_can_be_discarded()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var (id, _, students) = await NewQuizAsync(teacher);
        Ai.Busy();
        var scanId = await UploadAsync(teacher, id);
        Assert.Contains("Try again", (string)(await WaitAsync(teacher, scanId))["problem"]!);

        Ai.Reply(Reading((students[0].Admission, "", "7", 0.99)));
        (await teacher.PostAsync($"/api/v1/scans/{scanId}/retry", null)).EnsureSuccessStatusCode();
        Assert.Equal("NeedsReview", (string?)(await WaitAsync(teacher, scanId))["status"]);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsync($"/api/v1/scans/{scanId}/retry", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await teacher.PostAsync($"/api/v1/scans/{scanId}/discard", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync($"/api/v1/scans/{scanId}/file")).StatusCode);
        Assert.Equal(0, await MarksAsync(teacher, id));

        // A sheet without a table is a clear message, not an empty review.
        Ai.Reply("""{"rows":[]}""");
        Assert.Contains("No printed score table", (string)(await WaitAsync(teacher, await UploadAsync(teacher, id)))["problem"]!);
    }

    [PostgresFact]
    public async Task Only_real_pictures_and_only_the_classs_own_teacher()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var (id, _, students) = await NewQuizAsync(teacher);
        foreach (var bad in new byte[][] { "<svg/>"u8.ToArray(), "MZ not a picture"u8.ToArray(), [], [.. Png, .. new byte[5 * 1024 * 1024]] })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(teacher, id, bad)).StatusCode);
        Assert.Empty(Ai.Calls);

        Ai.Reply(Reading((students[0].Admission, "", "7", 0.99)));
        var scanId = await UploadAsync(teacher, id);
        await WaitAsync(teacher, scanId);
        foreach (var (email, status) in new[]
                 {
                     (Greenfield.TeacherEmail(2), HttpStatusCode.Forbidden), (Greenfield.ParentEmail(1), HttpStatusCode.Forbidden),
                     (Greenfield.StudentEmail(1), HttpStatusCode.Forbidden), (Riverside.AdminEmail, HttpStatusCode.NotFound),
                 })
        {
            var client = await fixture.SignInAsync(email);
            Assert.Equal(status, (await client.GetAsync($"/api/v1/scans/{scanId}")).StatusCode);
            Assert.Equal(status, (await client.GetAsync($"/api/v1/scans/{scanId}/file")).StatusCode);
            Assert.Equal(status, (await PostAsync(client, id, Png)).StatusCode);
        }
    }

    // ---- helpers ----

    private static string Reading(params (string Admission, string Name, string Mark, double Confidence)[] rows) => JsonSerializer.Serialize(new
    {
        rows = rows.Select(r => new { admissionNumber = r.Admission, name = r.Name, cells = new[] { new { text = r.Mark, confidence = r.Confidence } } }),
    });

    private static async Task<(Guid Id, Guid Section, List<(Guid Id, string Admission, string Name)> Students)> NewQuizAsync(HttpClient teacher)
    {
        var mine = (await teacher.GetFromJsonAsync<JsonArray>("/api/v1/me/assignments"))!.Single(a => (string?)a!["className"] == "JSS 2B" && (string?)a["subjectName"] == "Mathematics")!;
        var term = (Guid)(await teacher.GetFromJsonAsync<JsonObject>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
        var response = await teacher.PostAsJsonAsync("/api/v1/assessments", new
        {
            termId = term, schoolClassId = (Guid)mine["schoolClassId"]!, subjectId = (Guid)mine["subjectId"]!, kind = "Diagnostic", title = $"Scan {Guid.NewGuid():N}"[..14], maxScore = 10,
            sections = new[] { new { topicId = (Guid?)null, maxScore = 10 } },
        });
        response.EnsureSuccessStatusCode();
        var id = (Guid)(await response.Content.ReadFromJsonAsync<JsonObject>())!["assessment"]!["id"]!;
        var grid = (await teacher.GetFromJsonAsync<JsonObject>($"/api/v1/assessments/{id}/scores"))!;
        return (id, (Guid)grid["assessment"]!["sections"]![0]!["id"]!, grid["students"]!.AsArray().Select(s => ((Guid)s!["studentId"]!, (string)s["admissionNumber"]!, (string)s["name"]!)).ToList());
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid assessmentId, byte[] file) =>
        client.PostAsync($"/api/v1/assessments/{assessmentId}/scans", new MultipartFormDataContent { { new ByteArrayContent(file), "file", "sheet.png" } });

    private static async Task<Guid> UploadAsync(HttpClient client, Guid assessmentId)
    {
        var response = await PostAsync(client, assessmentId, Png);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (Guid)(await response.Content.ReadFromJsonAsync<JsonObject>())!["id"]!;
    }

    private static async Task<JsonObject> WaitAsync(HttpClient client, Guid scanId)
    {
        for (var i = 0; i < 100; i++)
        {
            var scan = (await client.GetFromJsonAsync<JsonObject>($"/api/v1/scans/{scanId}"))!;
            if ((string?)scan["status"] != "Reading" || scan["problem"] is not null) return scan;
            await Task.Delay(100);
        }

        throw new TimeoutException("The sheet was not read.");
    }

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, Guid scanId, params (Guid Student, Guid Section, decimal? Score)[] marks) =>
        client.PostAsJsonAsync($"/api/v1/scans/{scanId}/approve", new { scores = marks.Select(m => new { studentId = m.Student, sectionId = m.Section, score = m.Score }) });

    private static async Task<int> MarksAsync(HttpClient client, Guid assessmentId) =>
        (await client.GetFromJsonAsync<JsonObject>($"/api/v1/assessments/{assessmentId}/scores"))!["students"]!.AsArray().Count(s => s!["scores"]![0] is not null);
}
