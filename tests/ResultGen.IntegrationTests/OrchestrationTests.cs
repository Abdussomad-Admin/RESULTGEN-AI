using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Assessments;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>ADR-0015: AI workflows from the API to the database, with a fake model. Riverside is used for the class
/// reviews, so the Greenfield data other tests rely on does not change.</summary>
[Collection(PostgresCollection.Name)]
public sealed class OrchestrationTests(PostgresApiFixture fixture)
{
    private const string Runs = "/api/v1/ai/orchestration/runs", Paths = "/api/v1/ai/learning-paths";
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield, Riverside = DevelopmentSeeder.Riverside;

    private FakeAiModelProvider Ai => fixture.Factory.FakeAi;

    [PostgresFact]
    public async Task A_class_review_runs_every_agent_saves_drafts_for_review_and_sends_no_names()
    {
        Ai.Reset();
        ScriptAgents();
        var teacher = await fixture.SignInAsync(Riverside.TeacherEmail(1));
        var ids = await IdsAsync(Riverside, "JSS 2A", "MTH");

        var started = await teacher.PostAsJsonAsync(Runs, new { workflow = "ClassTermReview", ids.TermId, ids.SchoolClassId, ids.SubjectId });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var again = await teacher.PostAsJsonAsync(Runs, new { workflow = "ClassTermReview", ids.TermId, ids.SchoolClassId, ids.SubjectId });
        var run = await WaitAsync(teacher, (Guid)(await started.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!);
        if (again.StatusCode == HttpStatusCode.Accepted) await WaitAsync(teacher, (Guid)(await again.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!);
        else Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        Assert.True((string?)run["info"]!["status"] == "Succeeded", run.ToJsonString());
        var steps = run["steps"]!.AsArray().ToDictionary(s => (string)s!["key"]!, s => s!);
        Assert.Equal(6, steps.Count);
        Assert.Null((string?)steps["assessment-intelligence"]["model"]); // every section has a topic: code was enough
        Assert.Equal("Skipped", (string?)steps["progress-monitoring"]["status"]); // Riverside has no interventions
        foreach (var key in new[] { "performance-analysis", "learning-gap-detection", "teacher-intervention", "learning-path" })
        {
            Assert.Equal("Succeeded", (string?)steps[key]["status"]);
            Assert.Equal("fake-gemma", (string?)steps[key]["model"]);
        }

        // The two independent agents overlapped, and the later ones waited for both.
        DateTimeOffset At(string key, string field) => (DateTimeOffset)steps[key][field]!;
        Assert.True(At("performance-analysis", "startedAt") < At("learning-gap-detection", "finishedAt"));
        Assert.True(At("learning-gap-detection", "startedAt") < At("performance-analysis", "finishedAt"));
        Assert.True(At("teacher-intervention", "startedAt") >= At("performance-analysis", "finishedAt"));
        Assert.True(At("learning-path", "startedAt") >= At("learning-gap-detection", "finishedAt"));

        var plan = await teacher.GetFromJsonAsync<JsonNode>($"/api/v1/ai/recommendations/{steps["teacher-intervention"]["resultId"]}");
        Assert.Equal("Pending", (string?)plan!["info"]!["status"]);
        var path = await teacher.GetFromJsonAsync<JsonNode>($"{Paths}/{steps["learning-path"]["resultId"]}");
        Assert.Equal("Pending", (string?)path!["info"]!["status"]);

        using var scope = ScopeFor(Riverside, out var db);
        var names = await db.Students.Select(s => new { s.FirstName, s.LastName, s.AdmissionNumber }).ToListAsync();
        var prompts = string.Join("\n", Ai.Calls.Select(c => c[1].Text));
        Assert.DoesNotContain("Riverside", prompts);
        Assert.All(names, n =>
        {
            Assert.DoesNotContain(n.AdmissionNumber, prompts);
            Assert.DoesNotMatch($@"\b{n.LastName}\b", prompts);
            Assert.DoesNotMatch($@"\b{n.FirstName}\b", prompts);
        });
    }

    [PostgresFact]
    public async Task When_the_model_is_down_the_computed_figures_are_still_there_and_the_run_says_so()
    {
        Ai.Reset();
        foreach (var prompt in new[] { PromptLibrary.PerformanceAnalysisV1, PromptLibrary.LearningGapDetectionV1, PromptLibrary.TeacherInterventionV1, PromptLibrary.LearningPathV1 })
            Ai.Agent(prompt, (_, _) => throw new FakeProviderException(503));
        var teacher = await fixture.SignInAsync(Riverside.TeacherEmail(1));
        var ids = await IdsAsync(Riverside, "JSS 2B", "MTH");

        var run = await StartAsync(teacher, new { workflow = "ClassTermReview", ids.TermId, ids.SchoolClassId, ids.SubjectId });

        Assert.Equal("PartlySucceeded", (string?)run["info"]!["status"]);
        var steps = run["steps"]!.AsArray().ToDictionary(s => (string)s!["key"]!, s => s!);
        Assert.Equal("Partial", (string?)steps["learning-gap-detection"]["status"]);
        Assert.NotEmpty(steps["learning-gap-detection"]["evidence"]!["gaps"]!.AsArray());
        Assert.Null(steps["learning-gap-detection"]["output"]);
        Assert.Equal("Failed", (string?)steps["learning-path"]["status"]);
        Assert.Contains("busy", (string?)steps["learning-path"]["message"]);
    }

    [PostgresFact]
    public async Task A_suggested_topic_changes_nothing_until_a_teacher_accepts_it()
    {
        Ai.Reset();
        ScriptAgents();
        Ai.Agent(PromptLibrary.AssessmentIntelligenceV1, (_, _) => Task.FromResult(Json(
            new AssessmentAdvice("One section has no topic.", [new TopicSuggestion("A3-1", "Matter", "The title names the topic.")], "The questions were not seen."))));
        var ids = await IdsAsync(Riverside, "JSS 2B", "BSC");
        Guid sectionId;
        using (ScopeFor(Riverside, out var db))
        {
            var quiz = new Assessment
            {
                TermId = ids.TermId, SchoolClassId = ids.SchoolClassId, SubjectId = ids.SubjectId, Kind = AssessmentKind.Diagnostic,
                Title = "Matter quiz", Date = new DateOnly(2026, 12, 15), MaxScore = 10,
            };
            var section = new AssessmentSection { AssessmentId = quiz.Id, MaxScore = 10 };
            db.Assessments.Add(quiz);
            db.AssessmentSections.Add(section);
            await db.SaveChangesAsync();
            sectionId = section.Id;
        }

        var teacher = await fixture.SignInAsync(Riverside.TeacherEmail(1));
        var run = await StartAsync(teacher, new { workflow = "ClassTermReview", ids.TermId, ids.SchoolClassId, ids.SubjectId });
        var url = $"{Runs}/{run["info"]!["id"]}/topic-suggestions";
        async Task<Guid?> TopicAsync()
        {
            using var scope = ScopeFor(Riverside, out var db);
            return await db.AssessmentSections.Where(s => s.Id == sectionId).Select(s => s.TopicId).SingleAsync();
        }

        Assert.Equal("Matter", (string?)run["steps"]![0]!["output"]!["suggestions"]![0]!["topic"]);
        Assert.Null(await TopicAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync(url, new { section = "A1-1", topic = "Matter" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync(url, new { section = "A3-1", topic = "Algebra" })).StatusCode);

        var applied = await teacher.PostAsJsonAsync(url, new { section = "A3-1", topic = "Matter" });
        applied.EnsureSuccessStatusCode();
        Assert.Equal("A3-1", (string?)(await applied.Content.ReadFromJsonAsync<JsonNode>())!["mappedSections"]![0]);
        Assert.NotNull(await TopicAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(url, new { section = "A3-1", topic = "Energy" })).StatusCode);
    }

    [PostgresFact]
    public async Task Parents_see_a_learning_path_only_after_approval_and_only_for_their_own_child()
    {
        Ai.Reset();
        ScriptAgents();
        // Parent 1's second child, in JSS 2B, has gaps in Basic Science.
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var otherParent = await fixture.SignInAsync(Greenfield.ParentEmail(2));
        var ids = await IdsAsync(Greenfield, "JSS 2B", "BSC");
        Guid student;
        using (ScopeFor(Greenfield, out var db)) student = await db.Students.Where(s => s.AdmissionNumber == "GFC/2026/031").Select(s => s.Id).SingleAsync();

        async Task<int> SeenAsync(HttpClient who) => (await who.GetFromJsonAsync<JsonArray>("/api/v1/my-children/learning-paths"))!.Count(p => (string?)p!["subjectName"] == "Basic Science");
        var request = new { workflow = "StudentLearningPath", ids.TermId, ids.SubjectId, studentId = student };
        var run = await StartAsync(teacher, request);
        var id = (Guid)run["steps"]![0]!["resultId"]!;

        Assert.Equal(0, await SeenAsync(parent));
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(Runs, request)).StatusCode); // one path per student and subject
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.GetAsync($"{Paths}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await parent.PostAsJsonAsync(Runs, request)).StatusCode);

        var draft = (await teacher.GetFromJsonAsync<JsonNode>($"{Paths}/{id}"))!;
        var content = draft["content"]!.DeepClone();
        content["weeks"]![0]!["resources"]![0] = "https://example.com";
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync($"{Paths}/{id}/edit", new { content })).StatusCode);
        content["weeks"]![0]!["resources"]![0] = "The class notebook";
        (await teacher.PostAsJsonAsync($"{Paths}/{id}/edit", new { content, reassessmentDate = "2027-02-15" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync($"{Paths}/{id}/approve", new { note = "" })).StatusCode);

        Assert.Equal(1, await SeenAsync(parent));
        Assert.Equal(0, await SeenAsync(otherParent));
        var seen = (await parent.GetFromJsonAsync<JsonArray>("/api/v1/my-children/learning-paths"))!.Single(p => (Guid)p!["id"]! == id)!;
        Assert.Equal("2027-02-15", (string?)seen["reassessmentDate"]);
        Assert.Equal("The class notebook", (string?)seen["content"]!["weeks"]![0]!["resources"]![0]);
    }

    [PostgresFact]
    public async Task Runs_and_paths_follow_the_teachers_classes_and_the_school()
    {
        Ai.Reset();
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var english = await fixture.SignInAsync(Greenfield.TeacherEmail(2)); // no Mathematics
        var riverside = await fixture.SignInAsync(Riverside.AdminEmail);
        var ids = await IdsAsync(Greenfield, "JSS 2A", "MTH");
        var seeded = (await admin.GetFromJsonAsync<JsonArray>(Runs))!.Single(r => (string?)r!["workflow"] == "ClassTermReview" && (string?)r["className"] == "JSS 2A" && (string?)r["subjectName"] == "Mathematics")!;
        var path = (await admin.GetFromJsonAsync<JsonArray>($"{Paths}?status=Approved"))!.First(p => (string?)p!["subjectName"] == "Mathematics")!;

        foreach (var outsider in new[] { english, riverside })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{Runs}/{seeded["id"]}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{Paths}/{path["id"]}")).StatusCode);
            Assert.DoesNotContain(await outsider.GetFromJsonAsync<JsonArray>(Runs) ?? [], r => (Guid)r!["id"]! == (Guid)seeded["id"]!);
        }

        var request = new { workflow = "ClassTermReview", ids.TermId, ids.SchoolClassId, ids.SubjectId };
        Assert.Equal(HttpStatusCode.Forbidden, (await english.PostAsJsonAsync(Runs, request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await riverside.PostAsJsonAsync(Runs, request)).StatusCode);
        Assert.Empty(Ai.Calls);
    }

    [PostgresFact]
    public async Task The_demo_seed_has_a_finished_review_with_all_agents_and_an_approved_path()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
        var review = (await teacher.GetFromJsonAsync<JsonArray>(Runs))!.Single(r => (string?)r!["workflow"] == "ClassTermReview" && (string?)r["className"] == "JSS 2A" && (string?)r["subjectName"] == "Mathematics")!;
        var run = (await teacher.GetFromJsonAsync<JsonNode>($"{Runs}/{review["id"]}"))!;

        Assert.All(run["steps"]!.AsArray(), s => Assert.True((string?)s!["status"] == "Succeeded", $"{s["key"]}: {s["status"]} {s["message"]}"));
        Assert.All(run["steps"]!.AsArray().Skip(1), s => Assert.Equal("demo-sample", (string?)s!["model"]));
        Assert.Contains(await parent.GetFromJsonAsync<JsonArray>("/api/v1/my-children/learning-paths") ?? [], p => (string?)p!["subjectName"] == "Mathematics");
    }

    [PostgresFact]
    public async Task A_run_cut_off_by_a_restart_is_closed_and_not_started_twice()
    {
        var ids = await IdsAsync(Greenfield, "JSS 2A", "BSC");
        var run = new OrchestrationRun
        {
            Workflow = WorkflowKind.ClassTermReview, Status = RunStatus.Running, TermId = ids.TermId, SchoolClassId = ids.SchoolClassId, SubjectId = ids.SubjectId,
            CreatedAt = DateTimeOffset.UtcNow.AddHours(-1), StartedAt = DateTimeOffset.UtcNow.AddHours(-1),
        };
        run.Steps.Add(new OrchestrationStep { RunId = run.Id, Key = "performance-analysis", Status = StepStatus.Running });
        using (ScopeFor(Greenfield, out var db))
        {
            db.OrchestrationRuns.Add(run);
            await db.SaveChangesAsync();
        }

        // The worker in the test API checks for interrupted runs each time it looks at the queue.
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var closed = await WaitAsync(admin, run.Id);
        Assert.Equal("Failed", (string?)closed["info"]!["status"]);
        Assert.Contains("interrupted", (string?)closed["steps"]![0]!["message"]);
    }

    // ---- helpers ----

    private static string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), InterventionEvidence.Json);

    private static T Read<T>(string prompt) => JsonSerializer.Deserialize<T>(prompt[prompt.IndexOf('{')..(prompt.LastIndexOf('}') + 1)], InterventionEvidence.Json)!;

    /// <summary>Valid replies built from the evidence. The two parallel agents wait for each other, so the test would
    /// time out if they did not overlap.</summary>
    private void ScriptAgents()
    {
        var both = new Barrier();
        AnalysisReport Report(string topic, decimal number) => new("The figures are below.", [new(topic, "This topic needs attention.", $"The figure is {number.ToString(System.Globalization.CultureInfo.InvariantCulture)}.", "Check a few scripts.")], "Marks do not show why.");
        Ai.Agent(PromptLibrary.PerformanceAnalysisV1, async (p, ct) =>
        {
            await both.MeetAsync(ct);
            var e = Read<ClassPerformance>(p);
            return Json(Report(e.TopicsWeakestFirst[0].Topic, e.TopicsWeakestFirst[0].AveragePercent));
        });
        Ai.Agent(PromptLibrary.LearningGapDetectionV1, async (p, ct) =>
        {
            await both.MeetAsync(ct);
            var e = Read<GapDetection>(p);
            return Json(Report(e.Gaps[0].Topic, e.Gaps[0].StudentsBelowThreshold));
        });
        Ai.Agent(PromptLibrary.TeacherInterventionV1, (p, _) =>
        {
            var weak = Read<TeacherInterventionInput>(p).WeakTopics[0];
            return Task.FromResult(Json(new InterventionPlan("Support for one topic.",
                [new InterventionItem("Catch-up", weak.Topic, weak.StudentsBelowThreshold.Select(s => s.Student).ToList(), "small-group", ["Worked examples"], 2, "Quiz", $"{weak.StudentsBelowThreshold.Count} students.", "medium")],
                "Marks do not show why.")));
        });
        Ai.Agent(PromptLibrary.LearningPathV1, (p, _) => Task.FromResult(Json(new LearningPathContent("Short weekly practice.",
            Read<LearningPathInput>(p).Weeks.Select(w => new PathWeek(w.Week, w.Topic, w.Difficulty, "Can explain the idea.", ["Read the notes"], ["Question one?", "Question two?"], ["Class textbook"], "Explain it aloud.")).ToList(),
            "Marks do not show the working."))));
    }

    private sealed class Barrier
    {
        private readonly TaskCompletionSource _met = new();
        private int _count;

        public Task MeetAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref _count) >= 2) _met.TrySetResult();
            return _met.Task.WaitAsync(ct);
        }
    }

    private IServiceScope ScopeFor(DevelopmentSeeder.SchoolSeed school, out ResultGenDbContext db)
    {
        var scope = fixture.Factory.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(db.Schools.Single(s => s.Slug == school.Slug).Id, null, SchoolRole.SchoolAdmin);
        return scope;
    }

    private async Task<(Guid TermId, Guid SchoolClassId, Guid SubjectId)> IdsAsync(DevelopmentSeeder.SchoolSeed school, string className, string subjectCode)
    {
        using var scope = ScopeFor(school, out var db);
        return (await db.Terms.Where(t => t.IsCurrent).Select(t => t.Id).FirstAsync(),
            await db.SchoolClasses.Where(c => c.Name == className).Select(c => c.Id).SingleAsync(),
            await db.Subjects.Where(s => s.Code == subjectCode).Select(s => s.Id).SingleAsync());
    }

    private static async Task<JsonNode> StartAsync(HttpClient client, object request)
    {
        var response = await client.PostAsJsonAsync(Runs, request);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return await WaitAsync(client, (Guid)(await response.Content.ReadFromJsonAsync<JsonNode>())!["info"]!["id"]!);
    }

    private static async Task<JsonNode> WaitAsync(HttpClient client, Guid id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var run = (await client.GetFromJsonAsync<JsonNode>($"{Runs}/{id}"))!;
            if ((string?)run["info"]!["status"] is not ("Queued" or "Running")) return run;
            if (DateTime.UtcNow > deadline) throw new TimeoutException(run.ToJsonString());
            await Task.Delay(150);
        }
    }
}
