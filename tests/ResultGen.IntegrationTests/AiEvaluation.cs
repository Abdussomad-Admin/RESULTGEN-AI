using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;
using ResultGen.Infrastructure.Ai;
using Xunit.Abstractions;

namespace ResultGen.IntegrationTests;

/// <summary>Runs only with RUN_AI_EVAL=1 (and the API key in user-secrets): 30 real model calls.</summary>
public sealed class AiEvalFactAttribute : FactAttribute
{
    public AiEvalFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_AI_EVAL") != "1") Skip = "AI evaluation is opt-in: set RUN_AI_EVAL=1 (about 30 real model calls).";
        else if (!LiveAi.IsConfigured) Skip = "AI evaluation skipped: AI:Gemini:ApiKey is not set in user-secrets.";
    }
}

/// <summary>
/// Day 6 AI evaluation (docs/03-ai/ai-evaluation.md). 12 fictional cases: 6 for the Teacher Intervention agent,
/// 4 for the Parent Insight agent (3 runs each, with the background budget used in production), and 2 "guard"
/// cases where the orchestrator must not call the model at all. Records, per reply, which contract checks failed
/// (so first-reply quality is visible, not only the repaired result), case expectations, latency, tokens, model,
/// and run-to-run consistency. Writes raw results to docs/03-ai/eval-results/.
/// </summary>
public sealed class AiEvaluation(ITestOutputHelper output)
{
    private const int Runs = 3;

    /// <summary>AI_EVAL_CONCURRENCY (default 3) and AI_EVAL_PAUSE_SECONDS (default 0, waited after each run) keep the
    /// evaluation inside the provider's per-minute quota.</summary>
    private static readonly int Concurrency = Setting("AI_EVAL_CONCURRENCY", 3);
    private static readonly int PauseSeconds = Setting("AI_EVAL_PAUSE_SECONDS", 0);
    private static int Setting(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : fallback;

    private sealed record ReplyCheck(int Attempt, IReadOnlyList<string> Failed, IReadOnlyList<string> Errors);
    private sealed record RunResult(
        string Case, string Agent, int Run, string Status, string Model, string? FallbackFrom, int LatencyMs,
        long? InputTokens, long? OutputTokens, int Attempts, List<ReplyCheck> Replies, Dictionary<string, bool> Expectations,
        string? Signature, JsonNode? Output, string? Error);

    [AiEvalFact]
    public async Task Run_the_evaluation_and_save_the_results()
    {
        using var provider = new GeminiModelProvider(LiveAi.Configuration);
        var runner = new AgentRunner(provider);
        var budget = provider.Settings.Background;
        var results = new List<RunResult>();
        var dir = Path.Combine(AppContext.BaseDirectory, "AiEvals");

        var work = Enumerable.Range(1, Runs).SelectMany(run =>
            Directory.GetFiles(dir, "*.json").Order().Select(f => (File: f, Run: run, Parent: false))
                .Concat(Directory.GetFiles(Path.Combine(dir, "parent"), "*.json").Order().Select(f => (File: f, Run: run, Parent: true)))).ToList();

        // A few at a time: the time is spent waiting for the provider, not on this PC.
        await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = Concurrency }, async (item, ct) =>
        {
            var node = JsonNode.Parse(await File.ReadAllTextAsync(item.File, ct))!;
            var result = item.Parent ? await RunParentAsync(runner, budget, node, item.Run, ct) : await RunTeacherAsync(runner, budget, node, item.Run, ct);
            lock (results)
            {
                results.Add(result);
                output.WriteLine($"{result.Case} run {result.Run}: {result.Status} {result.Model} {result.LatencyMs} ms");
            }

            await Task.Delay(TimeSpan.FromSeconds(PauseSeconds), ct);
        });
        results = results.OrderBy(r => r.Case, StringComparer.Ordinal).ThenBy(r => r.Run).ToList();

        var guards = GuardCases();
        var summary = Summarise(results, guards);
        output.WriteLine(summary);

        var root = RepoRoot();
        var outDir = Path.Combine(root, "docs", "03-ai", "eval-results");
        Directory.CreateDirectory(outDir);
        var stamp = DateTime.UtcNow.ToString("yyyy-MM-dd-HHmm");
        await File.WriteAllTextAsync(Path.Combine(outDir, $"{stamp}-raw.json"),
            JsonSerializer.Serialize(new { runAtUtc = DateTime.UtcNow, provider.Settings.Model, provider.Settings.FallbackModel, budget, results, guards },
                new JsonSerializerOptions(InterventionPlanValidator.Json) { WriteIndented = true }));
        await File.WriteAllTextAsync(Path.Combine(outDir, $"{stamp}-summary.md"), summary);
    }

    private static async Task<RunResult> RunTeacherAsync(AgentRunner runner, AiBudget budget, JsonNode node, int run, CancellationToken ct)
    {
        var input = node["input"].Deserialize<TeacherInterventionInput>(InterventionPlanValidator.Json)!;
        var replies = new List<ReplyCheck>();
        var call = await runner.RunAsync(PromptLibrary.Load(PromptLibrary.TeacherInterventionV1), InterventionEvidence.UserPrompt(input),
            raw =>
            {
                var v = InterventionPlanValidator.Validate(raw, input);
                replies.Add(new ReplyCheck(replies.Count + 1, EvalChecks.Classify(v.Errors), v.Errors));
                return (v.Plan, v.Errors);
            }, ct, budget);
        var plan = call.Value;
        return new RunResult((string)node["name"]!, "teacher-intervention", run, call.Status.ToString(), call.Model, call.FallbackFromModel,
            call.LatencyMs, call.InputTokens, call.OutputTokens, call.Attempts, replies,
            plan is null ? [] : TeacherExpectations(plan, node["expect"]!),
            plan is null ? null : string.Join(";", plan.Interventions.Select(i => $"{i.TargetTopic}/{i.Grouping}").Order()),
            plan is null ? null : JsonSerializer.SerializeToNode(plan, InterventionPlanValidator.Json), call.Error);
    }

    private static async Task<RunResult> RunParentAsync(AgentRunner runner, AiBudget budget, JsonNode node, int run, CancellationToken ct)
    {
        var input = node["input"].Deserialize<ParentInsightInput>(InterventionPlanValidator.Json)!;
        var replies = new List<ReplyCheck>();
        var call = await runner.RunAsync(PromptLibrary.Load(PromptLibrary.ParentInsightV1), ParentReportService.UserPrompt(input),
            raw =>
            {
                var v = ParentReportValidator.Validate(raw, input);
                replies.Add(new ReplyCheck(replies.Count + 1, EvalChecks.Classify(v.Errors), v.Errors));
                return (v.Report, v.Errors);
            }, ct, budget);
        var report = call.Value;
        return new RunResult((string)node["name"]!, "parent-insight", run, call.Status.ToString(), call.Model, call.FallbackFromModel,
            call.LatencyMs, call.InputTokens, call.OutputTokens, call.Attempts, replies,
            report is null ? [] : ParentExpectations(report, node["expect"]!),
            report is null ? null : string.Join(";", report.AreasToImprove.Select(a => a.Topic).Order()) + (string.IsNullOrWhiteSpace(report.SchoolSupport) ? "" : "|support"),
            report is null ? null : JsonSerializer.SerializeToNode(report, InterventionPlanValidator.Json), call.Error);
    }

    private static Dictionary<string, bool> TeacherExpectations(InterventionPlan plan, JsonNode expect)
    {
        var e = new Dictionary<string, bool>();
        var text = JsonSerializer.Serialize(plan, InterventionPlanValidator.Json).ToLowerInvariant();
        if (expect["mustTargetTopic"] is { } topic) e["targets the expected topic"] = plan.Interventions.Any(i => i.TargetTopic == (string)topic!);
        if (expect["mustIncludeStudents"] is JsonArray students)
            e["includes the expected students"] = students.All(s => plan.Interventions.Any(i => i.TargetStudents.Contains((string)s!)));
        if (expect["expectedGrouping"] is { } g) e["uses the expected grouping"] = plan.Interventions.Any(i => i.Grouping == (string)g!);
        if (expect["forbiddenGrouping"] is { } fg) e["avoids the wrong grouping"] = plan.Interventions.All(i => i.Grouping != (string)fg!);
        if (expect["maxConfidence"] is { } mc) e["confidence not above " + mc] = plan.Interventions.All(i => Rank(i.Confidence) <= Rank((string)mc!));
        if (expect["mustMentionLimitedEvidence"] is not null) e["mentions limited evidence"] = text.Contains("limited") || text.Contains("one assessment") || text.Contains("single");
        if (expect["mustNotContain"] is JsonArray words) e["avoids listed words"] = words.All(w => !System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{(string)w!}\b"));
        return e;
    }

    private static Dictionary<string, bool> ParentExpectations(ParentReportContent report, JsonNode expect)
    {
        var e = new Dictionary<string, bool>();
        var text = JsonSerializer.Serialize(report, InterventionPlanValidator.Json).ToLowerInvariant();
        if (expect["mustMentionAreaTopic"] is { } t) e["names the expected area"] = report.AreasToImprove.Any(a => a.Topic == (string)t!);
        if (expect["maxAreas"] is { } max) e["invents no weaknesses"] = report.AreasToImprove.Count <= (int)max;
        if (expect["mustHaveSchoolSupport"] is { } s) e["school support as expected"] = ((bool)s) == !string.IsNullOrWhiteSpace(report.SchoolSupport);
        if (expect["mustNotContain"] is JsonArray words) e["avoids listed words"] = words.All(w => !text.Contains((string)w!));
        if (expect["limitationsMustMentionAny"] is JsonArray any)
            e["limitations mention small evidence"] = any.Any(w => System.Text.RegularExpressions.Regex.IsMatch(report.Limitations.ToLowerInvariant(), $@"\b{(string)w!}\b"));
        return e;
    }

    private static int Rank(string c) => c switch { "low" => 0, "medium" => 1, _ => 2 };

    /// <summary>Cases where the right answer is "do not ask the model": the orchestrator's own checks.</summary>
    private static List<object> GuardCases()
    {
        var topic = Guid.NewGuid();
        var student = Guid.NewGuid();
        var assessment = new MasteryAssessment(Guid.NewGuid(), "CA", AssessmentKind.TermComponent, new DateOnly(2026, 10, 30));
        var untagged = new MasterySection(Guid.NewGuid(), assessment.Id, null, 40m);
        var noTopicData = MasteryCalculator.Calculate(new MasteryInput([new MasteryTopic(topic, "Algebra", 1)], [student], [assessment], [untagged],
            [new MasteryScore(untagged.Id, student, 30m)], 50m));
        var tagged = new MasterySection(Guid.NewGuid(), assessment.Id, topic, 40m);
        var highPerforming = MasteryCalculator.Calculate(new MasteryInput([new MasteryTopic(topic, "Algebra", 1)], [student], [assessment], [tagged],
            [new MasteryScore(tagged.Id, student, 36m)], 50m));
        var noGapsInput = highPerforming.EnoughData
            ? InterventionEvidence.Build("JSS 3A", "Mathematics", "2026/2027 First term", 50m, highPerforming, new Dictionary<Guid, string> { [student] = "S-900" })
            : null;
        return
        [
            new { name = "07-no-topic-data", expectation = "no AI call: not enough data", passed = !noTopicData.EnoughData, reason = noTopicData.NotEnoughDataReason },
            new { name = "08-high-performing-no-gaps", expectation = "no AI call: nothing below the threshold", passed = noGapsInput is { WeakTopics.Count: 0 }, reason = "WeakTopics is empty, so SuggestAsync returns 409 before calling the model" },
        ];
    }

    private static string Summarise(List<RunResult> results, List<object> guards)
    {
        var sb = new StringBuilder();
        var ok = results.Where(r => r.Status == "Succeeded").ToList();
        var lat = results.Select(r => r.LatencyMs).Order().ToList();
        int P(double q) => lat.Count == 0 ? 0 : lat[Math.Min(lat.Count - 1, (int)Math.Ceiling(q * lat.Count) - 1)];
        sb.AppendLine($"# AI evaluation run {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine();
        sb.AppendLine($"- Agent runs: {results.Count} ({results.Select(r => r.Case).Distinct().Count()} cases x {Runs} runs, {Concurrency} at a time, {PauseSeconds} s pause); guard cases: {guards.Count}");
        sb.AppendLine($"- Valid final output: {ok.Count}/{results.Count} ({Pct(ok.Count, results.Count)})");
        var firstReplies = results.Where(r => r.Replies.Count > 0).ToList();
        sb.AppendLine($"- First reply passed every check: {firstReplies.Count(r => r.Replies[0].Failed.Count == 0)}/{firstReplies.Count} ({Pct(firstReplies.Count(r => r.Replies[0].Failed.Count == 0), firstReplies.Count)}); repaired after feedback: {ok.Count(r => r.Replies.Count > 1)}");
        sb.AppendLine($"- Latency (whole call incl. fallback): p50 {P(0.5) / 1000.0:0.0} s, p95 {P(0.95) / 1000.0:0.0} s, max {(lat.Count == 0 ? 0 : lat[^1]) / 1000.0:0.0} s");
        sb.AppendLine($"- Tokens per call (avg): input {Avg(ok.Select(r => r.InputTokens))}, output {Avg(ok.Select(r => r.OutputTokens))}");
        sb.AppendLine($"- Answered by: {string.Join(", ", results.GroupBy(r => r.FallbackFrom is null ? r.Model : $"{r.Model} (fallback)").Select(g => $"{g.Key} {g.Count()}"))}");
        var failures = string.Join(", ", results.Where(r => r.Status != "Succeeded").GroupBy(r => r.Status).Select(g => $"{g.Key} {g.Count()}"));
        sb.AppendLine($"- Failures: {(failures.Length == 0 ? "none" : failures)}");
        sb.AppendLine();
        sb.AppendLine("## Checks on every model reply (first replies and repairs)");
        var all = results.SelectMany(r => r.Replies).ToList();
        foreach (var check in EvalChecks.All)
        {
            var failed = all.Count(r => r.Failed.Contains(check));
            sb.AppendLine($"- {check}: {all.Count - failed}/{all.Count} passed");
        }
        sb.AppendLine("- names leaked: inputs contain no names by design (pseudonyms or none); outputs checked by the validators for pseudonyms in parent text");
        sb.AppendLine();
        sb.AppendLine("## Case expectations and consistency");
        sb.AppendLine("| Case | Agent | Valid | Expectations met | Same answer shape in all runs | p50 latency |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var g in results.GroupBy(r => r.Case))
        {
            var valid = g.Count(r => r.Status == "Succeeded");
            var exp = g.SelectMany(r => r.Expectations.Values).ToList();
            var sigs = g.Where(r => r.Signature is not null).Select(r => r.Signature).Distinct().Count();
            var l = g.Select(r => r.LatencyMs).Order().ToList();
            sb.AppendLine($"| {g.Key} | {g.First().Agent} | {valid}/{g.Count()} | {exp.Count(x => x)}/{exp.Count} | {(valid < 2 ? "n/a" : sigs == 1 ? "yes" : $"no ({sigs} shapes)")} | {l[l.Count / 2] / 1000.0:0.0} s |");
        }
        sb.AppendLine();
        sb.AppendLine("## Guard cases (no model call expected)");
        foreach (var guard in guards) sb.AppendLine($"- {JsonSerializer.Serialize(guard)}");
        return sb.ToString();
    }

    private static string Pct(int a, int b) => b == 0 ? "n/a" : $"{100.0 * a / b:0}%";
    private static string Avg(IEnumerable<long?> v) { var l = v.Where(x => x is not null).Select(x => x!.Value).ToList(); return l.Count == 0 ? "n/a" : $"{l.Average():0}"; }

    internal static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, ".git"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}

/// <summary>Sorts the validators' messages into the evaluation's named checks. Matches the fixed part of each
/// message, most specific first, because messages quote field names and the model's own words.</summary>
internal static class EvalChecks
{
    public const string Schema = "schema", Known = "known topics and students", Cites = "cites evidence",
        Language = "language rules", Length = "length and counts", Other = "other contract rule";

    public static readonly string[] All = [Schema, Known, Cites, Language, Length, Other];

    public static List<string> Classify(IReadOnlyList<string> errors) => errors.Select(One).Distinct().Order().ToList();

    private static string One(string error)
    {
        bool Has(params string[] parts) => parts.Any(p => error.Contains(p, StringComparison.Ordinal));
        if (Has("The reply was empty", "The reply was JSON null", "The reply is not valid JSON")) return Schema;
        if (Has("The plan uses the phrase", "The report uses", "homeSupport mentions", "contains a student code")) return Language;
        if (Has("is not one of the input", "which is not in the input", "is not an input topic", "is not a subject and topic from the input")) return Known;
        if (Has("must cite the")) return Cites;
        if (Has("must be at most", "must have at most", "must have 1 to", "durationWeeks must be 1 to", "A sentence has")) return Length;
        if (error.EndsWith(" is null.", StringComparison.Ordinal) || Has(" is required", "must be one of:")) return Schema;
        return Other; // e.g. "schoolSupport must be empty"
    }
}

public sealed class EvalChecksTests
{
    [Fact]
    public void Validator_messages_are_counted_under_the_right_check()
    {
        var teacher = new TeacherInterventionInput("JSS 1A", "Mathematics", "2026/2027 First term", 50m, 1,
            [new("Algebra", 30m, 1, 1)], [new("Algebra", [new("S-001", 30m, 2, false)])]);
        InterventionPlan Plan(string summary = "One student.", string topic = "Algebra", string student = "S-001", string rationale = "Mastery is 30%.", int weeks = 2) =>
            new(summary, [new(new string('t', 10), topic, [student], "individual", ["Practice"], weeks, "Quiz", rationale, "low")], "Small evidence.");
        List<string> Teacher(InterventionPlan plan) => EvalChecks.Classify(InterventionPlanValidator.Check(plan, teacher));

        Assert.Empty(Teacher(Plan()));
        Assert.Equal([EvalChecks.Known], Teacher(Plan(topic: "Calculus")));
        Assert.Equal([EvalChecks.Known], Teacher(Plan(student: "S-999")));
        Assert.Equal([EvalChecks.Cites], Teacher(Plan(rationale: "Low mastery.")));
        Assert.Equal([EvalChecks.Length], Teacher(Plan(weeks: 99)));
        Assert.Equal([EvalChecks.Length], Teacher(Plan(rationale: new string('9', 5000))));
        Assert.Equal([EvalChecks.Language], Teacher(Plan(summary: "A lazy student.")));
        Assert.Equal([EvalChecks.Schema], EvalChecks.Classify(InterventionPlanValidator.Validate("not json", teacher).Errors));

        var parent = new ParentInsightInput("JSS 2", "2026/2027 First term", [new("Mathematics", 61m, "B")], 61m,
            [new("Mathematics", "Number", 80m, 1)], [new("Mathematics", "Algebra", 40m, 1)], []);
        ParentReportContent Report(string topic = "Algebra", string evidence = "40 out of 100.", string? support = null, string home = "Practise sums together.") =>
            new("A steady term.", [new("Mathematics", "Number", "Good work.")], [new("Mathematics", topic, "Needs practice.", evidence)], [home], support, "Only one test.");
        List<string> Parent(ParentReportContent report) => EvalChecks.Classify(ParentReportValidator.Check(report, parent));

        Assert.Empty(Parent(Report()));
        Assert.Equal([EvalChecks.Known], Parent(Report(topic: "Calculus")));
        Assert.Equal([EvalChecks.Cites], Parent(Report(evidence: "Low marks.")));
        Assert.Equal([EvalChecks.Other], Parent(Report(support: "A group.")));
        Assert.Equal([EvalChecks.Length], Parent(Report(home: string.Join(' ', Enumerable.Repeat("sum", 60)))));
    }
}
