using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>
/// Day 6, ADR-0013: AI requests as background jobs. Queueing returns 202 at once after every check; the
/// AiJobWorker hosted in the test API runs the job with the job's own school, user and role; only the person
/// who queued a job can see it; failures are stored with a message the page can show; and the start date of
/// interventions decides which assessments count toward the baseline.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AiJobTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;
    private static readonly DevelopmentSeeder.SchoolSeed Riverside = DevelopmentSeeder.Riverside;

    private FakeAiModelProvider Ai => fixture.Factory.FakeAi;

    [PostgresFact]
    public async Task A_queued_intervention_job_runs_in_the_background_and_creates_a_pending_plan()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        Ai.Reply(PlanFor(insights));

        var queued = await teacher.PostAsJsonAsync("/api/v1/ai/jobs/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        var job = (await queued.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.Contains((string?)job["status"], new[] { "Queued", "Running", "Succeeded" });
        Assert.NotNull(queued.Headers.Location);

        var done = await WaitAsync(teacher, (Guid)job["id"]!);
        Assert.Equal("Succeeded", (string?)done["status"]);
        var recommendation = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/ai/recommendations/{done["resultId"]}"))!;
        Assert.Equal("Pending", (string?)recommendation["info"]!["status"]);
        Assert.Equal("JSS 2B", (string?)recommendation["info"]!["className"]);

        // The worker ran with the teacher's identity: the execution and audit name them.
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var stored = await db.AiJobs.IgnoreQueryFilters().SingleAsync(j => j.Id == (Guid)job["id"]!);
        var execution = await db.AIExecutions.IgnoreQueryFilters().SingleAsync(e => e.RecommendationId == stored.ResultId);
        Assert.Equal(stored.RequestedByUserId, execution.RequestedByUserId);
        Assert.Equal(stored.SchoolId, execution.SchoolId);

        // Only the person who queued it sees the job.
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher2.GetAsync($"/api/v1/ai/jobs/{job["id"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/ai/jobs/{job["id"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.GetAsync($"/api/v1/ai/jobs/{job["id"]}")).StatusCode);
    }

    [PostgresFact]
    public async Task A_failed_job_stores_a_message_for_the_page_and_saves_no_plan()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        Ai.Reply("Here are my ideas!").Reply("Still not JSON.");

        var queued = await teacher.PostAsJsonAsync("/api/v1/ai/jobs/interventions", Request(insights));
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);

        var done = await WaitAsync(teacher, (Guid)(await queued.Content.ReadFromJsonAsync<JsonNode>())!["id"]!);
        Assert.Equal("Failed", (string?)done["status"]);
        Assert.Equal(502, (int)done["errorStatus"]!);
        Assert.Contains("safety and format checks", (string?)done["error"]);
        Assert.Null(done["resultId"]?.GetValue<Guid?>());
    }

    [PostgresFact]
    public async Task Checks_fail_at_once_and_queue_nothing()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var before = await JobCountAsync();

        // Not this teacher's subject; parents cannot generate; JSS 2B results are not published.
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.PostAsJsonAsync("/api/v1/ai/jobs/interventions", Request(insights))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.PostAsJsonAsync("/api/v1/ai/jobs/interventions", Request(insights))).StatusCode);
        var jss2BChild = await StudentIdAsync("GFC/2026/031");
        Assert.Equal(HttpStatusCode.Conflict,
            (await teacher.PostAsJsonAsync("/api/v1/ai/jobs/parent-reports", new { termId = (Guid)insights["termId"]!, studentId = jss2BChild })).StatusCode);

        Ai.Configured = false;
        try
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await teacher.PostAsJsonAsync("/api/v1/ai/jobs/interventions", Request(insights))).StatusCode);
        }
        finally
        {
            Ai.Configured = true;
        }

        Assert.Equal(before, await JobCountAsync());
        Assert.Empty(Ai.Calls);
    }

    [PostgresFact]
    public async Task Interventions_start_on_the_chosen_date_and_reject_a_start_before_the_term()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "BSC");
        Ai.Reply(PlanFor(insights));
        var created = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));
        created.EnsureSuccessStatusCode();
        var id = (Guid)(await created.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!;
        (await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/approve", new { note = (string?)null })).EnsureSuccessStatusCode();

        var defaults = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/interventions/default-start/{insights["termId"]}"))!;
        Assert.NotNull((string?)defaults["startDate"]);

        var tooEarly = await teacher.PostAsJsonAsync($"/api/v1/interventions/from-recommendation/{id}", new { startDate = "2026-09-14" });
        Assert.Equal(HttpStatusCode.BadRequest, tooEarly.StatusCode);

        var ok = await teacher.PostAsJsonAsync($"/api/v1/interventions/from-recommendation/{id}", new { startDate = "2026-12-11" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var summary = (await ok.Content.ReadFromJsonAsync<JsonArray>())!.Single()!;
        Assert.Equal("2026-12-11", (string?)summary["startDate"]);
    }

    // ---- helpers ----

    private static async Task<JsonNode> WaitAsync(HttpClient client, Guid jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var job = (await client.GetFromJsonAsync<JsonNode>($"/api/v1/ai/jobs/{jobId}"))!;
            if ((string?)job["status"] is "Succeeded" or "Failed") return job;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Job {jobId} is still {job["status"]}.");
            await Task.Delay(200);
        }
    }

    private async Task<int> JobCountAsync()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().AiJobs.IgnoreQueryFilters().CountAsync();
    }

    private async Task<Guid> StudentIdAsync(string admissionNumber)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().Students.IgnoreQueryFilters()
            .Where(s => s.AdmissionNumber == admissionNumber).Select(s => s.Id).SingleAsync();
    }

    private static object Request(JsonNode insights) =>
        new { termId = (Guid)insights["termId"]!, schoolClassId = (Guid)insights["schoolClassId"]!, subjectId = (Guid)insights["subjectId"]! };

    private string PlanFor(JsonNode insights)
    {
        var weakest = insights["topicsWeakestFirst"]![0]!;
        var ids = weakest["needingSupport"]!.AsArray().Select(s => (Guid)s!["studentId"]!).ToList();
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var codes = db.Students.IgnoreQueryFilters().Where(s => ids.Contains(s.Id)).Select(s => s.PseudonymCode).ToList();
        var plan = new InterventionPlan($"{codes.Count} students are below 50% in {weakest["name"]}.",
            [new InterventionItem($"{weakest["name"]} catch-up", (string)weakest["name"]!, codes, "small-group",
                ["Worked examples"], 2, "10-mark quiz", $"{codes.Count} students below 50%.", "medium")],
            "Scores do not show why answers were wrong.");
        return JsonSerializer.Serialize(plan, InterventionPlanValidator.Json);
    }

    private static async Task<JsonNode> ClassInsightsAsync(HttpClient client, string className, string subjectCode)
    {
        var term = (Guid)(await client.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
        var options = (await client.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!;
        var option = options.First(o => (string?)o!["className"] == className && (string?)o["subjectCode"] == subjectCode)!;
        return (await client.GetFromJsonAsync<JsonNode>($"/api/v1/insights/classes/{term}/{option["schoolClassId"]}/{option["subjectId"]}"))!;
    }
}
