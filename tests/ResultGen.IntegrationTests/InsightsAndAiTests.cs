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
/// Day 4 against PostgreSQL with a fake AI model: insights scope and isolation, the orchestrator (save Pending,
/// timeout, repair, invalid output), pseudonymised prompts and the review flow.
/// Seed: teacher 1 teaches Mathematics and Basic Science in JSS 2A and 2B; teacher 2 teaches English, Social
/// Studies and Civic Education in JSS 2A only. In each class, 4 students strong overall are weak in Algebra.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class InsightsAndAiTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;
    private static readonly DevelopmentSeeder.SchoolSeed Riverside = DevelopmentSeeder.Riverside;

    private FakeAiModelProvider Ai => fixture.Factory.FakeAi;

    // ---- Insights ----

    [PostgresFact]
    public async Task Class_insights_show_algebra_as_the_weakest_maths_topic_with_the_seeded_students()
    {
        // JSS 2B is seeded with only the CA and Exam (JSS 2A also has the Day 5 demo reassessment). Other tests in
        // the shared database may add a Diagnostic reassessment here, so at least the two term assessments count.
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");

        Assert.True((bool)insights["enoughData"]!);
        Assert.Equal(50m, (decimal)insights["threshold"]!);
        Assert.True((int)insights["assessmentCount"]! >= 2);
        var weakest = insights["topicsWeakestFirst"]![0]!;
        Assert.Equal("Algebra", (string?)weakest["name"]);
        var needing = weakest["needingSupport"]!.AsArray();
        Assert.True(needing.Count >= 4, $"Only {needing.Count} students flagged in Algebra.");
        Assert.All(needing, s => Assert.True((decimal)s!["percent"]! < 50m));
        Assert.Equal(20, insights["students"]!.AsArray().Count);
    }

    [PostgresFact]
    public async Task Student_insight_has_the_evidence_behind_each_figure()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var student = insights["topicsWeakestFirst"]![0]!["needingSupport"]![0]!;

        var detail = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/insights/students/{insights["termId"]}/{student["studentId"]}"))!;

        // Teacher 1 teaches Basic Science and Mathematics only, so only those subjects appear.
        Assert.Equal(["Basic Science", "Mathematics"], detail["subjects"]!.AsArray().Select(s => (string)s!["subjectName"]!));
        var algebra = detail["subjects"]![1]!["topics"]!.AsArray().Single(t => (string?)t!["name"] == "Algebra")!;
        Assert.Equal("Gap", (string?)algebra["level"]);
        var evidence = algebra["evidence"]!.AsArray();
        Assert.True(evidence.Count >= 2); // CA and Exam, plus any reassessment another test scored
        Assert.Equal((int)algebra["assessmentCount"]!, evidence.Select(e => (Guid)e!["assessmentId"]!).Distinct().Count());
        var earned = evidence.Sum(e => (decimal)e!["score"]!);
        var available = evidence.Sum(e => (decimal)e!["maxScore"]!);
        Assert.Equal(earned, (decimal)algebra["earned"]!);
        Assert.Equal(Math.Round(earned / available * 100, 1, MidpointRounding.AwayFromZero), (decimal)algebra["percent"]!);
    }

    [PostgresFact]
    public async Task Insights_respect_teacher_scope_parents_and_other_schools()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var term = await TermIdAsync(admin);
        var url = $"/api/v1/insights/classes/{term}/{await ClassIdAsync(admin, "JSS 2A")}/{await SubjectIdAsync(admin, "MTH")}";

        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.GetAsync(url)).StatusCode);

        var options = (await teacher2.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!;
        Assert.Equal(3, options.Count);
        Assert.All(options, o => Assert.Equal("JSS 2A", (string?)o!["className"]));
    }

    [PostgresFact]
    public async Task Only_admins_change_the_gap_threshold_within_limits()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));

        Assert.Equal(HttpStatusCode.Forbidden, (await teacher.PutAsJsonAsync("/api/v1/insights/settings", new { gapThreshold = 40 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/insights/settings", new { gapThreshold = 95 })).StatusCode);

        try
        {
            var saved = await admin.PutAsJsonAsync("/api/v1/insights/settings", new { gapThreshold = 40 });
            saved.EnsureSuccessStatusCode();
            var insights = await ClassInsightsAsync(teacher, "JSS 2A", "MTH");
            Assert.Equal(40m, (decimal)insights["threshold"]!);
            Assert.All(insights["topicsWeakestFirst"]![0]!["needingSupport"]!.AsArray(), s => Assert.True((decimal)s!["percent"]! < 40m));
        }
        finally
        {
            (await admin.PutAsJsonAsync("/api/v1/insights/settings", new { gapThreshold = 50 })).EnsureSuccessStatusCode();
        }
    }

    // ---- Orchestrator with the fake model ----

    [PostgresFact]
    public async Task Suggest_saves_a_pending_recommendation_from_pseudonymised_evidence_only()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2A", "MTH");
        Ai.Reply(PlanFor(insights));

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var recommendation = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.Equal("Pending", (string?)recommendation["info"]!["status"]);
        Assert.Equal(PromptLibrary.TeacherInterventionV1, (string?)recommendation["promptVersion"]);
        Assert.True((bool)recommendation["canReview"]!);
        // Our UI gets names for the pseudonyms; the model never did.
        Assert.NotEmpty(recommendation["students"]!.AsArray());

        var prompt = string.Join("\n", Ai.Calls.Single().Select(m => m.Text));
        foreach (var student in insights["students"]!.AsArray())
        {
            foreach (var namePart in ((string)student!["name"]!).Split(' '))
            {
                Assert.DoesNotContain(namePart, prompt, StringComparison.OrdinalIgnoreCase);
            }

            Assert.DoesNotContain((string)student["admissionNumber"]!, prompt);
        }

        Assert.DoesNotContain(Greenfield.Name, prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"S-\d+", prompt);

        var execution = await ExecutionForAsync((Guid)recommendation["info"]!["id"]!);
        Assert.Equal(AiExecutionStatus.Succeeded, execution.Status);
        Assert.Equal(900, execution.InputTokens);
        Assert.Equal(250, execution.OutputTokens);
        Assert.Equal(1, execution.Attempts);
    }

    [PostgresFact]
    public async Task A_timeout_is_logged_and_saves_nothing()
    {
        Ai.Reset();
        Ai.TimeoutSeconds = 1;
        Ai.Hang();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var before = await CountsAsync();

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var after = await CountsAsync();
        Assert.Equal(before.Recommendations, after.Recommendations);
        Assert.Equal(before.Executions + 1, after.Executions);
        Assert.Equal(AiExecutionStatus.Timeout, (await LatestExecutionAsync()).Status);
    }

    [PostgresFact]
    public async Task Bad_output_is_repaired_once()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        Ai.Reply("Here are my ideas!").Reply(PlanFor(insights));

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, Ai.Calls.Count);
        Assert.Contains("rejected by the validator", Ai.Calls[1][^1].Text);
        var latest = await LatestExecutionAsync();
        Assert.Equal(AiExecutionStatus.Succeeded, latest.Status);
        Assert.Equal(2, latest.Attempts);
    }

    [PostgresFact]
    public async Task Output_that_stays_invalid_is_logged_and_never_saved()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var labelling = PlanFor(insights).Replace("Algebra catch-up", "Catch-up for lazy students");
        Ai.Reply(labelling).Reply(labelling);
        var before = await CountsAsync();

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(before.Recommendations, (await CountsAsync()).Recommendations);
        var latest = await LatestExecutionAsync();
        Assert.Equal(AiExecutionStatus.InvalidOutput, latest.Status);
        Assert.Contains("labels children", latest.Error);
    }

    // ---- Model fallback (ADR-0011) ----

    [PostgresFact]
    public async Task A_busy_primary_model_falls_back_and_the_plan_says_which_model_answered()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        Ai.Busy(503);
        var backup = Ai.UseFallback().Reply(PlanFor(insights), 700, 300);

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var recommendation = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.Equal("fake-flash", (string?)recommendation["model"]);
        Assert.Equal("fake-gemma", (string?)recommendation["fallbackFromModel"]);
        Assert.Single(Ai.Calls);
        Assert.Single(backup.Calls);

        var execution = await ExecutionForAsync((Guid)recommendation["info"]!["id"]!);
        Assert.Equal(AiExecutionStatus.Succeeded, execution.Status);
        Assert.Equal("fake-flash", execution.Model);
        Assert.Equal("fake-gemma", execution.FallbackFromModel);
        Assert.Equal(2, execution.Attempts);
        Assert.Equal(700, execution.InputTokens);
    }

    [PostgresFact]
    public async Task A_busy_primary_without_a_fallback_gives_a_clear_error_and_saves_nothing()
    {
        Ai.Reset();
        Ai.Busy(503);
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var before = await CountsAsync();

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("busy", await response.Content.ReadAsStringAsync());
        Assert.Equal(before.Recommendations, (await CountsAsync()).Recommendations);
        var latest = await LatestExecutionAsync();
        Assert.Equal(AiExecutionStatus.Error, latest.Status);
        Assert.Null(latest.FallbackFromModel);
        Assert.Contains("No fallback model is configured", latest.Error);
    }

    [PostgresFact]
    public async Task When_primary_and_fallback_both_fail_nothing_is_saved()
    {
        Ai.Reset();
        Ai.TimeoutSeconds = 1;
        Ai.Hang();
        Ai.UseFallback().Busy(503);
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var before = await CountsAsync();

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("main and backup models", await response.Content.ReadAsStringAsync());
        var after = await CountsAsync();
        Assert.Equal(before.Recommendations, after.Recommendations);
        Assert.Equal(before.Executions + 1, after.Executions);
        var latest = await LatestExecutionAsync();
        Assert.Equal(AiExecutionStatus.Error, latest.Status);
        Assert.Equal("fake-flash", latest.Model);
        Assert.Equal("fake-gemma", latest.FallbackFromModel);
        Assert.Contains("No reply within 1 seconds", latest.Error);
    }

    [PostgresFact]
    public async Task Without_a_key_ai_is_not_configured_and_insights_still_work()
    {
        Ai.Reset();
        Ai.Configured = false;
        try
        {
            var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
            var insights = await ClassInsightsAsync(teacher, "JSS 2A", "MTH");

            var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));
            var status = (await teacher.GetFromJsonAsync<JsonNode>("/api/v1/ai/status"))!;

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.False((bool)status["configured"]!);
            Assert.Empty(Ai.Calls);
        }
        finally
        {
            Ai.Reset();
        }
    }

    [PostgresFact]
    public async Task Teachers_cannot_ask_for_unassigned_classes_and_parents_cannot_use_ai()
    {
        Ai.Reset();
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var insights = await ClassInsightsAsync(admin, "JSS 2B", "ENG");
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2)); // English in JSS 2A only
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));

        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.GetAsync("/api/v1/ai/recommendations")).StatusCode);
        Assert.Empty(Ai.Calls);
    }

    // ---- Review ----

    [PostgresFact]
    public async Task Review_edit_and_approve_then_no_second_decision()
    {
        var (teacher, id, insights) = await NewPendingAsync("JSS 2A");
        var pending = (await teacher.GetFromJsonAsync<JsonArray>("/api/v1/ai/recommendations?status=Pending"))!;
        Assert.Contains(pending, r => (Guid)r!["id"]! == id);

        var recommendation = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/ai/recommendations/{id}"))!;
        var plan = recommendation["plan"]!.DeepClone();
        plan["summary"] = "Edited by the teacher: start with the Algebra small group this week.";

        // An edit that names a student who is not in the evidence is refused.
        var badPlan = plan.DeepClone();
        badPlan["interventions"]![0]!["targetStudents"] = new JsonArray("S-99999");
        var refused = await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/edit", new { plan = badPlan, note = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var edited = await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/edit", new { plan, note = "Shortened the first week." });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var body = (await edited.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.Equal("Edited", (string?)body["info"]!["status"]);
        Assert.Equal("Edited by the teacher: start with the Algebra small group this week.", (string?)body["editedPlan"]!["summary"]);
        Assert.NotEqual((string?)body["plan"]!["summary"], (string?)body["editedPlan"]!["summary"]);
        Assert.False((bool)body["canReview"]!);

        var again = await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/approve", new { note = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.True(await AuditedAsync(id, "ai.recommendation.edited"));
    }

    [PostgresFact]
    public async Task Reject_needs_a_note_and_is_audited()
    {
        var (teacher, id, _) = await NewPendingAsync("JSS 2B");

        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/reject", new { note = "" })).StatusCode);
        var rejected = await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/reject", new { note = "We already run an Algebra club." });

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal("Rejected", (string?)(await rejected.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["status"]);
        Assert.True(await AuditedAsync(id, "ai.recommendation.rejected"));
    }

    [PostgresFact]
    public async Task Recommendations_are_isolated_by_school_and_teacher_assignment()
    {
        var (_, id, _) = await NewPendingAsync("JSS 2A");
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await riverside.GetAsync($"/api/v1/ai/recommendations/{id}")).StatusCode);
        Assert.DoesNotContain((await riverside.GetFromJsonAsync<JsonArray>("/api/v1/ai/recommendations"))!, r => (Guid)r!["id"]! == id);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.PostAsJsonAsync($"/api/v1/ai/recommendations/{id}/approve", new { })).StatusCode);

        // Teacher 2 does not teach Mathematics, so a Maths recommendation is not theirs to see.
        Assert.Equal(HttpStatusCode.NotFound, (await teacher2.GetAsync($"/api/v1/ai/recommendations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/ai/recommendations/{id}")).StatusCode);
    }

    // ---- helpers ----

    private async Task<(HttpClient Teacher, Guid Id, JsonNode Insights)> NewPendingAsync(string className)
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, className, "MTH");
        Ai.Reply(PlanFor(insights));
        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions", Request(insights));
        response.EnsureSuccessStatusCode();
        return (teacher, (Guid)(await response.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!, insights);
    }

    private static object Request(JsonNode insights) =>
        new { termId = (Guid)insights["termId"]!, schoolClassId = (Guid)insights["schoolClassId"]!, subjectId = (Guid)insights["subjectId"]! };

    /// <summary>A valid plan for the weakest topic, targeting the pseudonyms the API would send. The test reads the
    /// pseudonyms from the database because the API never exposes them outside AI evidence.</summary>
    private string PlanFor(JsonNode insights)
    {
        var weakest = insights["topicsWeakestFirst"]![0]!;
        var ids = weakest["needingSupport"]!.AsArray().Select(s => (Guid)s!["studentId"]!).ToList();
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var codes = db.Students.IgnoreQueryFilters().Where(s => ids.Contains(s.Id)).Select(s => s.PseudonymCode).ToList();
        var plan = new InterventionPlan(
            $"{codes.Count} students are below 50% in {weakest["name"]}.",
            [
                new InterventionItem($"{weakest["name"]} catch-up", (string)weakest["name"]!, codes, "small-group",
                    ["Worked examples", "Short daily practice"], 3, "10-mark diagnostic quiz",
                    $"{codes.Count} students below 50%; class average {weakest["averageMastery"]}%.", "medium"),
            ],
            "Scores do not show why answers were wrong.");
        return JsonSerializer.Serialize(plan, InterventionPlanValidator.Json);
    }

    private async Task<(int Recommendations, int Executions)> CountsAsync()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return (await db.AIRecommendations.IgnoreQueryFilters().CountAsync(), await db.AIExecutions.IgnoreQueryFilters().CountAsync());
    }

    private async Task<AIExecution> LatestExecutionAsync()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return await db.AIExecutions.IgnoreQueryFilters().OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).FirstAsync();
    }

    private async Task<AIExecution> ExecutionForAsync(Guid recommendationId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return await db.AIExecutions.IgnoreQueryFilters().SingleAsync(e => e.RecommendationId == recommendationId);
    }

    private async Task<bool> AuditedAsync(Guid id, string action)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return await db.AuditLogs.IgnoreQueryFilters().AnyAsync(l => l.EntityId == id && l.Action == action);
    }

    private static async Task<JsonNode> ClassInsightsAsync(HttpClient client, string className, string subjectCode)
    {
        var term = await TermIdAsync(client);
        var options = (await client.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!;
        var option = options.FirstOrDefault(o => (string?)o!["className"] == className && (string?)o["subjectCode"] == subjectCode);
        var classId = option is null ? await ClassIdAsync(client, className) : (Guid)option["schoolClassId"]!;
        var subjectId = option is null ? await SubjectIdAsync(client, subjectCode) : (Guid)option["subjectId"]!;
        return (await client.GetFromJsonAsync<JsonNode>($"/api/v1/insights/classes/{term}/{classId}/{subjectId}"))!;
    }

    private static async Task<Guid> TermIdAsync(HttpClient client) =>
        (Guid)(await client.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;

    private static async Task<Guid> ClassIdAsync(HttpClient client, string name) =>
        (Guid)(await client.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Single(c => (string?)c!["name"] == name)!["id"]!;

    private static async Task<Guid> SubjectIdAsync(HttpClient client, string code) =>
        (Guid)(await client.GetFromJsonAsync<JsonArray>("/api/v1/subjects"))!.Single(c => (string?)c!["code"] == code)!["id"]!;
}
