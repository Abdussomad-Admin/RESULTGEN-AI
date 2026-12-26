using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;
using static ResultGen.Infrastructure.Seeding.DevelopmentSeeder;

namespace ResultGen.IntegrationTests;

/// <summary>Releasing one test, and telling the right people, only them, and only once (ADR-0019).</summary>
[Collection(PostgresCollection.Name)]
public sealed class NotificationTests(PostgresApiFixture fixture)
{
    [PostgresFact]
    public async Task A_released_test_reaches_only_its_students_and_their_parents_and_only_once()
    {
        // JSS 2A: student1 is a child of parent1, student2 is not. Parent2's child is in JSS 2B.
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var student1 = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        var student2 = await fixture.SignInAsync(Greenfield.StudentEmail(2));
        var parent1 = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var parent2 = await fixture.SignInAsync(Greenfield.ParentEmail(2));
        var outsider = await fixture.SignInAsync(Riverside.StudentEmail(1));
        var title = $"Quiz {Guid.NewGuid():N}"[..14];
        var (id, students) = await CreateTestAsync(teacher, title);
        var (first, second) = (students[0], students[1]);

        // Nothing to release without marks. With marks but before the release, nobody sees anything.
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsync($"/api/v1/assessments/{id}/release", null)).StatusCode);
        await SaveAsync(teacher, id, first, 7);
        foreach (var client in new[] { student1, parent1 })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/released-results/{id}/{first}")).StatusCode);
            Assert.DoesNotContain(title, await client.GetStringAsync("/api/v1/released-results"));
        }

        // Only a teacher of this class and subject, or an admin.
        var otherTeacher = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        Assert.Equal(HttpStatusCode.Forbidden, (await otherTeacher.PostAsync($"/api/v1/assessments/{id}/release", null)).StatusCode);
        foreach (var client in new[] { student1, parent1 })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/assessments/{id}/release", null)).StatusCode);

        for (var i = 0; i < 2; i++) (await teacher.PostAsync($"/api/v1/assessments/{id}/release", null)).EnsureSuccessStatusCode();
        var mine = Assert.Single(await AboutAsync(student1, title));
        Assert.Equal($"Your Mathematics {title} result is out", (string)mine["title"]!);
        var childs = Assert.Single(await AboutAsync(parent1, title));
        Assert.EndsWith($"'s Mathematics {title} result is out", (string)childs["title"]!);
        foreach (var client in new[] { student2, parent2, outsider, teacher }) Assert.Empty(await AboutAsync(client, title));

        // The link opens exactly this result, and only for them.
        Assert.Equal($"/released/{id}/{first}", (string)mine["link"]!);
        foreach (var client in new[] { student1, parent1 })
        {
            var result = (await client.GetFromJsonAsync<JsonObject>($"/api/v1/released-results/{id}/{first}"))!;
            Assert.Equal((7m, 70m), ((decimal)result["total"]!, (decimal)result["percent"]!));
        }

        foreach (var client in new[] { student2, parent2, outsider })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/released-results/{id}/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher.GetAsync("/api/v1/released-results")).StatusCode);

        // A mark entered later: releasing again tells only the new student.
        await SaveAsync(teacher, id, second, 4);
        (await teacher.PostAsync($"/api/v1/assessments/{id}/release", null)).EnsureSuccessStatusCode();
        Assert.Single(await AboutAsync(student2, title));
        Assert.Single(await AboutAsync(student1, title));
        Assert.Single(await AboutAsync(parent1, title));

        // Taken back: hidden again, and no notification that leads nowhere.
        (await teacher.DeleteAsync($"/api/v1/assessments/{id}/release")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await student1.GetAsync($"/api/v1/released-results/{id}/{first}")).StatusCode);
        Assert.Empty(await AboutAsync(student1, title));

        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var log = await admin.GetStringAsync("/api/v1/audit-logs?entityType=Assessment&pageSize=100");
        Assert.Contains("assessment.released", log);
        Assert.Contains("assessment.release-withdrawn", log);
    }

    [PostgresFact]
    public async Task Notifications_are_personal_and_can_be_marked_as_read()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var student = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var title = $"Read {Guid.NewGuid():N}"[..14];
        var (id, students) = await CreateTestAsync(teacher, title);
        await SaveAsync(teacher, id, students[0], 5);
        await student.PostAsync("/api/v1/notifications/read-all", null);
        var parentUnread = await UnreadAsync(parent);
        (await teacher.PostAsync($"/api/v1/assessments/{id}/release", null)).EnsureSuccessStatusCode();

        Assert.Equal(1, await UnreadAsync(student));
        Assert.Equal(parentUnread + 1, await UnreadAsync(parent));
        var notification = (Guid)Assert.Single(await AboutAsync(student, title))["id"]!;
        Assert.Equal(HttpStatusCode.NotFound, (await parent.PostAsync($"/api/v1/notifications/{notification}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsync($"/api/v1/notifications/{notification}/read", null)).StatusCode);
        Assert.Equal(0, await UnreadAsync(student));
        Assert.Equal(parentUnread + 1, await UnreadAsync(parent)); // the parent's own one is untouched
        await parent.PostAsync("/api/v1/notifications/read-all", null);
        Assert.Equal(0, await UnreadAsync(parent));
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Factory.CreateHttpsClient().GetAsync("/api/v1/notifications")).StatusCode);
        await teacher.DeleteAsync($"/api/v1/assessments/{id}/release");
    }

    [PostgresFact]
    public async Task Publishing_the_term_tells_each_student_and_parent_and_unpublishing_takes_it_back()
    {
        var admin = await fixture.SignInAsync(Riverside.AdminEmail);
        var student = await fixture.SignInAsync(Riverside.StudentEmail(1));
        var parent = await fixture.SignInAsync(Riverside.ParentEmail(1));
        var other = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        var term = (Guid)(await admin.GetFromJsonAsync<JsonObject>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
        var jss2A = (Guid)(await admin.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Single(c => (string?)c!["name"] == "JSS 2A")!["id"]!;

        (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/publish", null)).EnsureSuccessStatusCode();
        try
        {
            // Published marks are read-only, and the list says so; a separate check outside the term result stays open.
            var listed = (await admin.GetFromJsonAsync<JsonArray>($"/api/v1/assessments?termId={term}&schoolClassId={jss2A}"))!;
            Assert.All(listed, a => Assert.Equal((string?)a!["kind"] == "TermComponent", (bool)a["isReadOnly"]!));
            Assert.Equal($"/?term={term}", (string)Assert.Single(await AboutAsync(student, "results are out"))["link"]!);
            Assert.StartsWith($"/my-results?term={term}&student=", (string)Assert.Single(await AboutAsync(parent, "results are out"))["link"]!);
            Assert.DoesNotContain(await AboutAsync(other, "results are out"), n => ((string)n["link"]!).Contains(term.ToString()));
        }
        finally
        {
            (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/unpublish", null)).EnsureSuccessStatusCode();
        }

        Assert.Empty(await AboutAsync(student, "results are out"));
        Assert.Empty(await AboutAsync(parent, "results are out"));
    }

    // ---- helpers ----

    /// <summary>A Mathematics quiz out of 10 for JSS 2A, and that class's student ids by admission number (student1 first).</summary>
    private static async Task<(Guid Id, List<Guid> Students)> CreateTestAsync(HttpClient teacher, string title)
    {
        var mine = (await teacher.GetFromJsonAsync<JsonArray>("/api/v1/me/assignments"))!.Single(a => (string?)a!["className"] == "JSS 2A" && (string?)a["subjectName"] == "Mathematics")!;
        var term = (Guid)(await teacher.GetFromJsonAsync<JsonObject>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
        var response = await teacher.PostAsJsonAsync("/api/v1/assessments", new
        {
            termId = term, schoolClassId = (Guid)mine["schoolClassId"]!, subjectId = (Guid)mine["subjectId"]!, kind = "Diagnostic", title, maxScore = 10,
            sections = new[] { new { topicId = (Guid?)null, maxScore = 10 } },
        });
        response.EnsureSuccessStatusCode();
        var id = (Guid)(await response.Content.ReadFromJsonAsync<JsonObject>())!["assessment"]!["id"]!;
        var grid = (await teacher.GetFromJsonAsync<JsonObject>($"/api/v1/assessments/{id}/scores"))!;
        return (id, grid["students"]!.AsArray().OrderBy(s => (string)s!["admissionNumber"]!, StringComparer.Ordinal).Select(s => (Guid)s!["studentId"]!).ToList());
    }

    private static async Task SaveAsync(HttpClient teacher, Guid id, Guid studentId, decimal score)
    {
        var section = (Guid)(await teacher.GetFromJsonAsync<JsonObject>($"/api/v1/assessments/{id}"))!["sections"]![0]!["id"]!;
        (await teacher.PutAsJsonAsync($"/api/v1/assessments/{id}/scores", new { scores = new[] { new { studentId, sectionId = section, score } } })).EnsureSuccessStatusCode();
    }

    private static async Task<List<JsonNode>> AboutAsync(HttpClient client, string text) =>
        (await client.GetFromJsonAsync<JsonObject>("/api/v1/notifications?pageSize=100"))!["items"]!.AsArray().Where(n => ((string)n!["title"]!).Contains(text)).Select(n => n!).ToList();

    private static async Task<int> UnreadAsync(HttpClient client) => (int)(await client.GetFromJsonAsync<JsonObject>("/api/v1/notifications/unread-count"))!["count"]!;
}
