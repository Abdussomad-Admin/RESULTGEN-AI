using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;
using ResultGen.Core.Interventions;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>
/// Day 5 against PostgreSQL with the fake AI: the seeded fictional intervention and its measured change,
/// interventions from an approved plan (frozen baselines, reassessment), scope and isolation, the Parent Insight
/// agent (privacy of the prompt, publish rule, fallback, parents see only approved reports of their own children)
/// and the learning dashboard. JSS 2A is published only inside one test and unpublished again.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class InterventionAndParentReportTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;
    private static readonly DevelopmentSeeder.SchoolSeed Riverside = DevelopmentSeeder.Riverside;

    private FakeAiModelProvider Ai => fixture.Factory.FakeAi;

    // ---- Interventions ----

    [PostgresFact]
    public async Task The_seeded_demo_intervention_shows_a_mixed_measured_change_with_caveats()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));

        var list = (await teacher.GetFromJsonAsync<JsonArray>("/api/v1/interventions"))!;
        var demo = list.Single(i => (string?)i!["title"] == InterventionSeed.Title)!;
        Assert.Equal("JSS 2A", (string?)demo["className"]);
        Assert.Equal("Algebra", (string?)demo["topicName"]);
        var reassessed = (int)demo["reassessed"]!;
        Assert.True(reassessed >= 3);
        Assert.Equal(reassessed, (int)demo["studentCount"]!);
        Assert.Equal(1, (int)demo["same"]!);
        Assert.Equal(1, (int)demo["declined"]!);
        Assert.Equal(reassessed - 2, (int)demo["improved"]!);

        var detail = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/interventions/{demo["id"]}"))!;
        Assert.Contains(InterventionOutcomeCalculator.NoComparisonGroup, detail["caveats"]!.AsArray().Select(c => (string)c!));
        Assert.All(detail["students"]!.AsArray(), s =>
        {
            Assert.True((decimal)s!["baselinePercent"]! < 50m);
            Assert.Equal((decimal)s["latestPercent"]! - (decimal)s["baselinePercent"]!, (decimal)s["changePoints"]!);
        });
        Assert.Equal(InterventionSeed.ReassessmentTitle, (string?)detail["reassessments"]![0]!["title"]);
    }

    [PostgresFact]
    public async Task An_approved_plan_becomes_interventions_with_frozen_baselines_and_reassessment_scores_show_change()
    {
        var (teacher, recommendationId, insights) = await NewPendingAsync("JSS 2B");

        // Pending plans cannot be turned into interventions.
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsync($"/api/v1/interventions/from-recommendation/{recommendationId}", null)).StatusCode);
        (await teacher.PostAsJsonAsync($"/api/v1/ai/recommendations/{recommendationId}/approve", new { note = (string?)null })).EnsureSuccessStatusCode();

        var created = await teacher.PostAsync($"/api/v1/interventions/from-recommendation/{recommendationId}", null);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var summary = (await created.Content.ReadFromJsonAsync<JsonArray>())!.Single()!;
        var id = (Guid)summary["id"]!;
        var weakest = insights["topicsWeakestFirst"]![0]!;
        var needing = weakest["needingSupport"]!.AsArray();
        Assert.Equal((string?)weakest["name"], (string?)summary["topicName"]);
        Assert.Equal(needing.Count, (int)summary["studentCount"]!);
        Assert.Equal(needing.Count, (int)summary["notYetReassessed"]!);
        Assert.Equal(recommendationId, (Guid)summary["sourceRecommendationId"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsync($"/api/v1/interventions/from-recommendation/{recommendationId}", null)).StatusCode);

        // Baselines are the mastery figures at the start.
        var detail = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/interventions/{id}"))!;
        var first = needing[0]!;
        var student = detail["students"]!.AsArray().Single(s => (Guid)s!["studentId"]! == (Guid)first["studentId"]!)!;
        Assert.Equal((decimal)first["percent"]!, (decimal)student["baselinePercent"]!);

        // Record a reassessment and score one student 10/20.
        var recorded = await teacher.PostAsJsonAsync($"/api/v1/interventions/{id}/reassessments", new { maxScore = 20 });
        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
        var assessmentId = (Guid)(await recorded.Content.ReadFromJsonAsync<JsonNode>())!["assessmentId"]!;
        var assessment = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/assessments/{assessmentId}"))!;
        Assert.Equal("Diagnostic", (string?)assessment["assessment"]!["kind"]);
        var sectionId = (Guid)assessment["sections"]![0]!["id"]!;
        (await teacher.PutAsJsonAsync($"/api/v1/assessments/{assessmentId}/scores",
            new { scores = new[] { new { studentId = (Guid)first["studentId"]!, sectionId, score = (decimal?)10m } } })).EnsureSuccessStatusCode();

        var after = (await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/interventions/{id}"))!;
        var updated = after["students"]!.AsArray().Single(s => (Guid)s!["studentId"]! == (Guid)first["studentId"]!)!;
        Assert.Equal((decimal)first["percent"]!, (decimal)updated["baselinePercent"]!); // frozen
        Assert.Equal(50m, (decimal)updated["latestPercent"]!);
        Assert.Equal(50m - (decimal)first["percent"]!, (decimal)updated["changePoints"]!);
        Assert.Equal(1, (int)after["info"]!["reassessed"]!);

        var completed = await teacher.PutAsJsonAsync($"/api/v1/interventions/{id}/status", new { status = "Completed" });
        Assert.Equal("Completed", (string?)(await completed.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["status"]);
    }

    [PostgresFact]
    public async Task Interventions_respect_teacher_scope_parents_and_other_schools()
    {
        var teacher1 = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);
        var demo = (await teacher1.GetFromJsonAsync<JsonArray>("/api/v1/interventions"))!.Single(i => (string?)i!["title"] == InterventionSeed.Title)!;
        var url = $"/api/v1/interventions/{demo["id"]}";

        Assert.Equal(HttpStatusCode.NotFound, (await teacher2.GetAsync(url)).StatusCode); // teaches English, not Maths
        Assert.DoesNotContain((await teacher2.GetFromJsonAsync<JsonArray>("/api/v1/interventions"))!, i => (string?)i!["subjectName"] == "Mathematics");
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.GetAsync("/api/v1/interventions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.GetAsync(url)).StatusCode);
        Assert.Empty((await riverside.GetFromJsonAsync<JsonArray>("/api/v1/interventions"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.PutAsJsonAsync($"{url}/status", new { status = "Completed" })).StatusCode);
    }

    [PostgresFact]
    public async Task A_teacher_creates_an_intervention_by_hand_only_for_students_in_the_class()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, "JSS 2B", "MTH");
        var other = await ClassInsightsAsync(teacher, "JSS 2A", "MTH");
        var geometry = insights["topicsInOrder"]!.AsArray().Single(t => (string?)t!["name"] == "Geometry")!;
        var students = insights["students"]!.AsArray().Take(2).Select(s => (Guid)s!["studentId"]!).ToArray();
        object Body(Guid[] ids) => new
        {
            termId = (Guid)insights["termId"]!, schoolClassId = (Guid)insights["schoolClassId"]!, subjectId = (Guid)insights["subjectId"]!,
            topicId = (Guid)geometry["topicId"]!, title = "Geometry practice pairs", description = "Peer practice, 2 weeks.", studentIds = ids,
        };

        var created = await teacher.PostAsJsonAsync("/api/v1/interventions", Body(students));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal(2, (int)(await created.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["studentCount"]!);

        var wrongClass = students.Append((Guid)other["students"]![0]!["studentId"]!).ToArray();
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync("/api/v1/interventions", Body(wrongClass))).StatusCode);
    }

    // ---- Parent Insight agent ----

    [PostgresFact]
    public async Task A_parent_report_needs_published_results()
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var term = await TermIdAsync(teacher);
        var jss2BChild = await StudentAsync("GFC/2026/031"); // JSS 2B is never published in tests

        var response = await teacher.PostAsJsonAsync("/api/v1/ai/parent-reports", new { termId = term, studentId = jss2BChild.Id });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(Ai.Calls);
    }

    [PostgresFact]
    public async Task Parent_report_prompt_is_anonymous_and_parents_see_only_approved_reports_of_their_own_children()
    {
        Ai.Reset();
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var parent1 = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var parent2 = await fixture.SignInAsync(Greenfield.ParentEmail(2));
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);
        var term = await TermIdAsync(admin);
        var jss2A = await ClassIdAsync(admin, "JSS 2A");
        var child = await StudentAsync("GFC/2026/001"); // parent 1's child in JSS 2A

        (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/publish", null)).EnsureSuccessStatusCode();
        try
        {
            // Gemma busy: the fallback writes the report and is recorded.
            Ai.Busy(503);
            Ai.UseFallback().ReplyFrom(ValidReportFor);
            var drafted = await teacher.PostAsJsonAsync("/api/v1/ai/parent-reports", new { termId = term, studentId = child.Id });
            Assert.Equal(HttpStatusCode.OK, drafted.StatusCode);
            var report = (await drafted.Content.ReadFromJsonAsync<JsonNode>())!;
            var id = (Guid)report["info"]!["id"]!;
            Assert.Equal("Pending", (string?)report["info"]!["status"]);
            Assert.Equal("fake-flash", (string?)report["model"]);
            Assert.Equal("fake-gemma", (string?)report["fallbackFromModel"]);
            Assert.Equal(child.FirstName, (string?)report["studentFirstName"]); // added for our UI only

            // The prompt has no name, admission number, pseudonym, class name or school name.
            var prompt = string.Join("\n", Ai.Fallback!.Calls.Single().Select(m => m.Text));
            foreach (var word in new[] { child.FirstName, child.LastName, child.AdmissionNumber, child.PseudonymCode, Greenfield.Name, "JSS 2A" })
            {
                Assert.DoesNotMatch($@"\b{Regex.Escape(word)}\b", prompt);
            }

            Assert.Contains("\"classLevel\":\"JSS 2\"", prompt);
            var execution = await ExecutionForReportAsync(id);
            Assert.Equal(ParentReportService.Agent, execution.Agent);
            Assert.Equal("fake-flash", execution.Model);

            // Pending: invisible to the parent.
            Assert.Equal(HttpStatusCode.NotFound, (await parent1.GetAsync($"/api/v1/my-children/reports/{id}")).StatusCode);
            Assert.Null((await ChildCardAsync(parent1, child.Id))["report"]);

            (await teacher.PostAsJsonAsync($"/api/v1/ai/parent-reports/{id}/approve", new { note = (string?)null })).EnsureSuccessStatusCode();

            var view = await parent1.GetAsync($"/api/v1/my-children/reports/{id}");
            Assert.Equal(HttpStatusCode.OK, view.StatusCode);
            var body = (await view.Content.ReadFromJsonAsync<JsonNode>())!;
            Assert.Equal(child.FirstName, (string?)body["childFirstName"]);
            Assert.Equal((Guid?)id, (Guid?)(await ChildCardAsync(parent1, child.Id))["report"]!["id"]);

            // Another family, another school and a second decision.
            Assert.Equal(HttpStatusCode.NotFound, (await parent2.GetAsync($"/api/v1/my-children/reports/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await riverside.GetAsync($"/api/v1/ai/parent-reports/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await parent1.GetAsync($"/api/v1/ai/parent-reports/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync($"/api/v1/ai/parent-reports/{id}/reject", new { note = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await parent1.PostAsJsonAsync("/api/v1/ai/parent-reports", new { termId = term, studentId = child.Id })).StatusCode);
        }
        finally
        {
            (await admin.PostAsync($"/api/v1/results/{term}/{jss2A}/unpublish", null)).EnsureSuccessStatusCode();
        }
    }

    // ---- Dashboards ----

    [PostgresFact]
    public async Task Learning_dashboard_is_scoped_and_parents_get_child_cards()
    {
        var teacher1 = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var teacher2 = await fixture.SignInAsync(Greenfield.TeacherEmail(2));
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));

        var mine = (await teacher1.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/learning"))!;
        Assert.False((bool)mine["schoolWide"]!);
        var weakest = mine["weakestTopics"]!.AsArray();
        Assert.NotEmpty(weakest);
        Assert.All(weakest, w => Assert.Contains((string)w!["subjectName"]!, new[] { "Mathematics", "Basic Science" }));
        Assert.Contains(mine["activeInterventions"]!.AsArray(), i => (string?)i!["title"] == InterventionSeed.Title);

        var theirs = (await teacher2.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/learning"))!;
        Assert.All(theirs["weakestTopics"]!.AsArray(), w => Assert.Equal("JSS 2A", (string?)w!["className"]));
        Assert.DoesNotContain(theirs["activeInterventions"]!.AsArray(), i => (string?)i!["subjectName"] == "Mathematics");

        Assert.True((bool)(await admin.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/learning"))!["schoolWide"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.GetAsync("/api/v1/dashboard/learning")).StatusCode);

        var cards = (await parent.GetFromJsonAsync<JsonArray>("/api/v1/my-children"))!;
        Assert.Equal(2, cards.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher1.GetAsync("/api/v1/my-children")).StatusCode);
    }

    /// <summary>The dashboard loads all classes in one batch; it must agree with each class's own insights page.</summary>
    [PostgresFact]
    public async Task Learning_dashboard_shows_the_same_numbers_as_the_insights_pages()
    {
        foreach (var email in new[] { Greenfield.AdminEmail, Greenfield.TeacherEmail(1), Greenfield.TeacherEmail(2) })
        {
            var client = await fixture.SignInAsync(email);
            var term = await TermIdAsync(client);
            var expected = new List<(string Class, string Subject, string Topic, decimal Mastery, int Below, int WithData)>();
            foreach (var option in (await client.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!)
            {
                var page = (await client.GetFromJsonAsync<JsonNode>($"/api/v1/insights/classes/{term}/{option!["schoolClassId"]}/{option["subjectId"]}"))!;
                if (!(bool)page["enoughData"]! || page["topicsWeakestFirst"]![0]!["averageMastery"] is not { } mastery) continue;
                var top = page["topicsWeakestFirst"]![0]!;
                expected.Add(((string)page["className"]!, (string)page["subjectName"]!, (string)top["name"]!, (decimal)mastery,
                    (int)top["studentsBelowThreshold"]!, (int)top["studentsWithData"]!));
            }

            var shown = (await client.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/learning"))!["weakestTopics"]!.AsArray()
                .Select(w => ((string)w!["className"]!, (string)w["subjectName"]!, (string)w["topicName"]!, (decimal)w["averageMastery"]!,
                    (int)w["studentsBelowThreshold"]!, (int)w["studentsWithData"]!)).ToList();

            Assert.NotEmpty(shown);
            Assert.Equal(Math.Min(6, expected.Count), shown.Count);
            Assert.All(shown, s => Assert.Contains(s, expected));
            Assert.Equal(expected.Select(e => e.Mastery).Order().Take(6), shown.Select(s => s.Item4));
        }
    }

    // ---- helpers ----

    /// <summary>A valid report for whatever evidence the API sent: a strength from the first subject, no areas, and
    /// school support only when the input lists some.</summary>
    private static string ValidReportFor(IReadOnlyList<Microsoft.Extensions.AI.ChatMessage> messages)
    {
        var user = messages.Last(m => m.Role == Microsoft.Extensions.AI.ChatRole.User).Text;
        var input = JsonSerializer.Deserialize<ParentInsightInput>(user[(user.IndexOf('{'))..], InterventionPlanValidator.Json)!;
        var report = new ParentReportContent(
            "Your child worked steadily this term.",
            [new ParentStrength(input.Subjects[0].Subject, null, "Your child did well in this subject.")],
            [],
            ["Ask your child to teach you one thing they learned this week."],
            input.SchoolSupport.Count > 0 ? "Your child is in a small support group at school." : null,
            "These results show marks, not the reasons behind them.");
        return JsonSerializer.Serialize(report, InterventionPlanValidator.Json);
    }

    private async Task<(HttpClient Teacher, Guid Id, JsonNode Insights)> NewPendingAsync(string className)
    {
        Ai.Reset();
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var insights = await ClassInsightsAsync(teacher, className, "MTH");
        var weakest = insights["topicsWeakestFirst"]![0]!;
        var ids = weakest["needingSupport"]!.AsArray().Select(s => (Guid)s!["studentId"]!).ToList();
        List<string> codes;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
            codes = db.Students.IgnoreQueryFilters().Where(s => ids.Contains(s.Id)).Select(s => s.PseudonymCode).ToList();
        }

        var plan = new InterventionPlan($"{codes.Count} students are below 50% in {weakest["name"]}.",
            [new InterventionItem($"{weakest["name"]} catch-up", (string)weakest["name"]!, codes, "small-group",
                ["Worked examples"], 2, "10-mark quiz", $"{codes.Count} students below 50%.", "medium")],
            "Scores do not show why answers were wrong.");
        Ai.Reply(JsonSerializer.Serialize(plan, InterventionPlanValidator.Json));
        var response = await teacher.PostAsJsonAsync("/api/v1/ai/interventions",
            new { termId = (Guid)insights["termId"]!, schoolClassId = (Guid)insights["schoolClassId"]!, subjectId = (Guid)insights["subjectId"]! });
        response.EnsureSuccessStatusCode();
        return (teacher, (Guid)(await response.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!, insights);
    }

    private async Task<ResultGen.Core.Students.Student> StudentAsync(string admissionNumber)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return await db.Students.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.AdmissionNumber == admissionNumber);
    }

    private async Task<AIExecution> ExecutionForReportAsync(Guid reportId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        return await db.AIExecutions.IgnoreQueryFilters().SingleAsync(e => e.ParentReportId == reportId);
    }

    private static async Task<JsonNode> ChildCardAsync(HttpClient parent, Guid studentId) =>
        (await parent.GetFromJsonAsync<JsonArray>("/api/v1/my-children"))!.Single(c => (Guid)c!["studentId"]! == studentId)!;

    private static async Task<JsonNode> ClassInsightsAsync(HttpClient client, string className, string subjectCode)
    {
        var term = await TermIdAsync(client);
        var option = (await client.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!
            .First(o => (string?)o!["className"] == className && (string?)o["subjectCode"] == subjectCode)!;
        return (await client.GetFromJsonAsync<JsonNode>($"/api/v1/insights/classes/{term}/{option["schoolClassId"]}/{option["subjectId"]}"))!;
    }

    private static async Task<Guid> TermIdAsync(HttpClient client) =>
        (Guid)(await client.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;

    private static async Task<Guid> ClassIdAsync(HttpClient client, string name) =>
        (Guid)(await client.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Single(c => (string?)c!["name"] == name)!["id"]!;
}
