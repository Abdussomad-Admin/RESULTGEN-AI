using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>Student logins (ADR-0016): a student reaches their own record and nothing else.</summary>
[Collection(PostgresCollection.Name)]
public sealed class StudentLoginTests(PostgresApiFixture fixture)
{
    private const string Mine = "/api/v1/my-learning";
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield, Riverside = DevelopmentSeeder.Riverside;

    [PostgresFact]
    public async Task A_student_sees_only_their_own_published_results_topics_and_approved_paths()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var chioma = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        Guid term, jss2A, me;
        string[] others;
        using (ScopeFor(Greenfield, out var db))
        {
            term = await db.Terms.Where(t => t.IsCurrent).Select(t => t.Id).SingleAsync();
            jss2A = await db.SchoolClasses.Where(c => c.Name == "JSS 2A").Select(c => c.Id).SingleAsync();
            me = await db.Students.Where(s => s.AdmissionNumber == "GFC/2026/001").Select(s => s.Id).SingleAsync();
            others = await db.Students.Where(s => s.Id != me).Select(s => s.AdmissionNumber).ToArrayAsync();
        }

        var before = (await chioma.GetFromJsonAsync<JsonNode>(Mine))!;
        Assert.Empty(before["results"]!.AsArray()); // nothing before publishing
        Assert.Empty(before["subjects"]!.AsArray());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/publish", null)).StatusCode);
        try
        {
            var text = await chioma.GetStringAsync(Mine);
            var page = JsonNode.Parse(text)!;
            var sheet = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{jss2A}"))!;
            var row = sheet["students"]!.AsArray().Single(s => (Guid)s!["studentId"]! == me)!;
            var result = Assert.Single(page["results"]!.AsArray())!;
            Assert.Equal((decimal)row["average"]!, (decimal)result["average"]!);
            Assert.Equal(5, result["subjects"]!.AsArray().Count);
            Assert.Equal(row["subjects"]!.AsArray().Select(s => (decimal?)s!["total"]), result["subjects"]!.AsArray().Select(s => (decimal?)s!["total"]));

            var maths = page["subjects"]!.AsArray().Single(s => (string?)s!["subjectName"] == "Mathematics")!;
            Assert.Equal(4, maths["topics"]!.AsArray().Count);
            Assert.Equal("Algebra", (string?)maths["topics"]!.AsArray().Last()!["topic"]); // strongest first
            var line = (await chioma.GetFromJsonAsync<JsonNode>($"{Mine}/progress"))!["subjects"]!.AsArray().Single(s => (string?)s!["subjectName"] == "Mathematics")!;
            Assert.True(line["terms"]![0]!["points"]!.AsArray().Count >= 2);

            // No rank, no class size, nobody else.
            Assert.DoesNotContain("position", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("rank", text, StringComparison.OrdinalIgnoreCase);
            Assert.All(others, number => Assert.DoesNotContain(number, text));

            // student2 is in the same class and gets different numbers.
            var second = JsonNode.Parse(await (await fixture.SignInAsync(Greenfield.StudentEmail(2))).GetStringAsync(Mine))!;
            Assert.NotEqual((decimal)result["average"]!, (decimal)second["results"]![0]!["average"]!);
            Assert.Empty(second["paths"]!.AsArray());
        }
        finally
        {
            await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/unpublish", null);
        }
    }

    [PostgresFact]
    public async Task A_student_can_tick_only_their_own_approved_activities()
    {
        var chioma = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        var path = (await chioma.GetFromJsonAsync<JsonNode>(Mine))!["paths"]!.AsArray().Single(p => (string?)p!["subjectName"] == "Mathematics")!;
        var item = (Guid)path["weeks"]![0]!["items"]![0]!["id"]!;

        Assert.Equal(HttpStatusCode.NoContent, (await MarkAsync(chioma, item, true)).StatusCode);
        Assert.Equal(1, await DoneAsync(chioma, (Guid)path["id"]!));
        // The teacher sees the count too.
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var info = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/ai/learning-paths/{path["id"]}"))!["info"]!;
        Assert.Equal(1, (int)info["itemsDone"]!);
        Assert.Equal((int)path["total"]!, (int)info["itemsTotal"]!);

        // Another student in the class, one in the other class, and one in another school all get "not found".
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var otherClass = await CreateLoginAsync(admin, Greenfield, "GFC/2026/040");
        foreach (var who in new[] { await fixture.SignInAsync(Greenfield.StudentEmail(2)), otherClass, await fixture.SignInAsync(Riverside.StudentEmail(1)) })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await MarkAsync(who, item, false)).StatusCode);
            Assert.DoesNotContain((await who.GetFromJsonAsync<JsonNode>(Mine))!["paths"]!.AsArray(), p => (Guid)p!["id"]! == (Guid)path["id"]!);
        }

        // Targets are not tickable, and a path that is still waiting for review cannot be ticked or seen.
        Guid target, pathId = (Guid)path["id"]!;
        using (ScopeFor(Greenfield, out var db))
            target = await db.LearningPathActivities.Where(a => a.LearningPathId == pathId && a.Kind == PathItemKind.Target).Select(a => a.Id).FirstAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await MarkAsync(chioma, target, true)).StatusCode);
        await SetStatusAsync(pathId, RecommendationStatus.Pending);
        try
        {
            Assert.Equal(HttpStatusCode.NotFound, (await MarkAsync(chioma, item, false)).StatusCode);
            Assert.DoesNotContain((await chioma.GetFromJsonAsync<JsonNode>(Mine))!["paths"]!.AsArray(), p => (Guid)p!["id"]! == pathId);
        }
        finally
        {
            await SetStatusAsync(pathId, RecommendationStatus.Approved);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await MarkAsync(chioma, item, false)).StatusCode);
        Assert.Equal(0, await DoneAsync(chioma, pathId));
    }

    /// <summary>Reads every mapped GET endpoint, so a new one cannot be forgotten: with the student's own school's real ids,
    /// only shared reference data (names of terms, classes, subjects, topics, grading) and their own page may answer.</summary>
    [PostgresFact]
    public async Task Every_other_endpoint_refuses_a_student()
    {
        string[] allowed =
        [
            "api/health", "api/v1/me", "api/v1/me/assignments", "api/v1/my-learning", "api/v1/my-learning/progress", "api/v1/sessions", "api/v1/classes", "api/v1/subjects",
            "api/v1/subjects/{subjectId:guid}/topics", "api/v1/assessment-components", "api/v1/grading-schemes",
            // Own rows only: NotificationTests proves it.
            "api/v1/notifications", "api/v1/notifications/unread-count", "api/v1/released-results", "api/v1/released-results/{assessmentId:guid}/{studentId:guid}",
        ];
        Dictionary<string, Guid> ids;
        using (ScopeFor(Greenfield, out var db))
        {
            var student = await db.Students.SingleAsync(s => s.AdmissionNumber == "GFC/2026/001");
            ids = new()
            {
                ["studentId"] = student.Id, ["termId"] = await db.Terms.Where(t => t.IsCurrent).Select(t => t.Id).SingleAsync(),
                ["schoolClassId"] = await db.SchoolClasses.Where(c => c.Name == "JSS 2A").Select(c => c.Id).SingleAsync(),
                ["subjectId"] = await db.Subjects.Where(s => s.Code == "MTH").Select(s => s.Id).SingleAsync(), ["id"] = student.Id,
            };
        }

        var me = await fixture.SignInAsync(Greenfield.StudentEmail(1));
        var routes = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(e => e.RoutePattern.RawText!.TrimStart('/')).Where(r => r.StartsWith("api/", StringComparison.Ordinal) && !r.StartsWith("api/auth", StringComparison.Ordinal))
            .Distinct().ToList();
        Assert.True(routes.Count > 25);

        var open = new List<string>();
        foreach (var route in routes.Except(allowed))
        {
            var url = "/" + System.Text.RegularExpressions.Regex.Replace(route, @"\{(\w+)(:\w+)?\}", m => (ids.TryGetValue(m.Groups[1].Value, out var id) ? id : ids["id"]).ToString());
            var status = (await me.GetAsync($"{url}?termId={ids["termId"]}&schoolClassId={ids["schoolClassId"]}&subjectId={ids["subjectId"]}")).StatusCode;
            if (status != HttpStatusCode.Forbidden) open.Add($"{route} -> {(int)status}");
        }

        Assert.True(open.Count == 0, "Open to students:\n" + string.Join("\n", open));
        Assert.Equal("Own", (await me.GetFromJsonAsync<MeBody>("/api/v1/me"))!.Permissions["self.view"]);

        // And the student page is not for staff or parents.
        foreach (var email in new[] { Greenfield.AdminEmail, Greenfield.TeacherEmail(1), Greenfield.ParentEmail(1) })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await fixture.SignInAsync(email)).GetAsync(Mine)).StatusCode);
    }

    [PostgresFact]
    public async Task An_admin_creates_and_removes_a_login_and_a_student_has_at_most_one()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var student = await StudentAsync(Greenfield, "GFC/2026/039");
        var login = $"/api/v1/students/{student}/login";
        var email = $"s-{Guid.NewGuid():N}@greenfield.demo";
        var body = new { email, password = ApiFactory.SeedPassword };

        Assert.Equal(HttpStatusCode.Forbidden, (await (await fixture.SignInAsync(Greenfield.TeacherEmail(1))).PostAsJsonAsync(login, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await fixture.SignInAsync(Riverside.AdminEmail)).PostAsJsonAsync(login, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(login, new { email, password = "weak" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(login, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(login, new { email = "second-" + email, body.password })).StatusCode);

        // The general "add person" endpoint cannot make an unlinked student account.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/users", new { email = "x-" + email, fullName = "X Y", role = "Student", body.password })).StatusCode);

        var me = await fixture.SignInAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await me.GetAsync(Mine)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(login)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), email, body.password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await me.GetAsync(Mine)).StatusCode); // a cookie from before the removal reaches nothing
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/students/{student}")).StatusCode); // the record stays
    }

    // ---- helpers ----

    private static Task<HttpResponseMessage> MarkAsync(HttpClient who, Guid id, bool done) => who.PutAsJsonAsync($"{Mine}/activities/{id}", new { done });

    private static async Task<int> DoneAsync(HttpClient who, Guid pathId) =>
        (int)(await who.GetFromJsonAsync<JsonNode>(Mine))!["paths"]!.AsArray().Single(p => (Guid)p!["id"]! == pathId)!["done"]!;

    private async Task<HttpClient> CreateLoginAsync(HttpClient admin, DevelopmentSeeder.SchoolSeed school, string admissionNumber)
    {
        var email = $"s-{Guid.NewGuid():N}@{school.EmailDomain}";
        var response = await admin.PostAsJsonAsync($"/api/v1/students/{await StudentAsync(school, admissionNumber)}/login", new { email, password = ApiFactory.SeedPassword });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return await fixture.SignInAsync(email);
    }

    private async Task<Guid> StudentAsync(DevelopmentSeeder.SchoolSeed school, string admissionNumber)
    {
        using (ScopeFor(school, out var db)) return await db.Students.Where(s => s.AdmissionNumber == admissionNumber).Select(s => s.Id).SingleAsync();
    }

    private async Task SetStatusAsync(Guid pathId, RecommendationStatus status)
    {
        using (ScopeFor(Greenfield, out var db))
        {
            (await db.LearningPaths.SingleAsync(p => p.Id == pathId)).Status = status;
            await db.SaveChangesAsync();
        }
    }

    private IServiceScope ScopeFor(DevelopmentSeeder.SchoolSeed school, out ResultGenDbContext db)
    {
        var scope = fixture.Factory.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var id = db.Schools.Where(s => s.Slug == school.Slug).Select(s => s.Id).Single();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(id, null, SchoolRole.SchoolAdmin);
        return scope;
    }
}
