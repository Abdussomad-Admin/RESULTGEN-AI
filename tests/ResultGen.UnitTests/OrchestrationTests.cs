using System.Collections.Concurrent;
using System.Text.Json;
using ResultGen.Core.Ai;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Assessments;
using ResultGen.Core.Common;
using ResultGen.Core.Insights;

namespace ResultGen.UnitTests;

public sealed class WorkflowEngineTests
{
    private readonly ConcurrentQueue<string> _log = new();
    private readonly List<Exception> _unexpected = [];

    private Task<IReadOnlyDictionary<string, StepOutcome>> Run(params WorkflowStep[] steps) => WorkflowEngine.RunAsync(steps,
        s => { _log.Enqueue($"start {s.Key}"); return Task.CompletedTask; },
        (s, _) => { _log.Enqueue($"end {s.Key}"); return Task.CompletedTask; },
        (_, ex) => _unexpected.Add(ex), CancellationToken.None);

    private static WorkflowStep Step(string key, string[]? needs = null, string[]? after = null,
        Func<StepContext, CancellationToken, Task<StepOutcome>>? run = null, int timeoutMs = 20_000) =>
        new(key, needs ?? [], after ?? [], TimeSpan.FromMilliseconds(timeoutMs), run ?? ((_, _) => Task.FromResult(new StepOutcome(StepStatus.Succeeded, Evidence: key))));

    [Fact]
    public async Task Steps_start_only_after_everything_they_wait_for_whatever_order_they_are_given_in()
    {
        await Run(Step("d", ["b", "c"]), Step("c", ["a"]), Step("b", after: ["a"]), Step("a"));

        var log = _log.ToList();
        foreach (var (later, earlier) in new[] { ("b", "a"), ("c", "a"), ("d", "b"), ("d", "c") })
            Assert.True(log.IndexOf($"start {later}") > log.IndexOf($"end {earlier}"), $"{later} started before {earlier} ended: {string.Join(", ", log)}");
    }

    [Fact]
    public async Task Independent_steps_run_at_the_same_time()
    {
        // Each step waits until the other has started, so running them one by one would never finish.
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        Func<StepContext, CancellationToken, Task<StepOutcome>> Meet(TaskCompletionSource mine, TaskCompletionSource other) => async (_, ct) =>
        {
            mine.SetResult();
            await other.Task.WaitAsync(ct);
            return new StepOutcome(StepStatus.Succeeded);
        };

        var outcomes = await Run(Step("x", run: Meet(first, second)), Step("y", run: Meet(second, first)));

        Assert.All(outcomes.Values, o => Assert.Equal(StepStatus.Succeeded, o.Status));
    }

    [Fact]
    public async Task A_step_over_its_time_limit_fails_and_the_others_still_run()
    {
        var outcomes = await Run(
            Step("slow", timeoutMs: 50, run: async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new StepOutcome(StepStatus.Succeeded); }),
            Step("needs-slow", ["slow"]), Step("after-slow", after: ["slow"]));

        Assert.Equal(StepStatus.Failed, outcomes["slow"].Status);
        Assert.Contains("did not finish", outcomes["slow"].Message);
        Assert.Equal(StepStatus.Skipped, outcomes["needs-slow"].Status);
        Assert.Equal(StepStatus.Succeeded, outcomes["after-slow"].Status);
        Assert.DoesNotContain("start needs-slow", _log);
    }

    [Fact]
    public async Task A_partial_step_still_hands_its_typed_evidence_on()
    {
        var outcomes = await Run(
            Step("figures", run: (_, _) => Task.FromResult(new StepOutcome(StepStatus.Partial, "AI busy", Evidence: "computed"))),
            Step("next", ["figures"], run: (c, _) => Task.FromResult(new StepOutcome(StepStatus.Succeeded, c.Evidence<string>("figures")))));

        Assert.Equal("computed", outcomes["next"].Message);
    }

    [Fact]
    public async Task Nothing_to_do_is_skipped_with_its_reason_and_a_bug_is_logged_but_not_shown()
    {
        var outcomes = await Run(
            Step("no-gaps", run: (_, _) => throw new ConflictException("No student is below the threshold.")),
            Step("path", ["no-gaps"]),
            Step("busy", run: (_, _) => throw new UpstreamFailedException("The AI service is busy.")),
            Step("bug", run: (_, _) => throw new InvalidOperationException("secret detail")));

        Assert.Equal((StepStatus.Skipped, "No student is below the threshold."), (outcomes["no-gaps"].Status, outcomes["no-gaps"].Message));
        Assert.Equal((StepStatus.Skipped, "No student is below the threshold."), (outcomes["path"].Status, outcomes["path"].Message));
        Assert.Equal((StepStatus.Failed, "The AI service is busy."), (outcomes["busy"].Status, outcomes["busy"].Message));
        Assert.Equal(StepStatus.Failed, outcomes["bug"].Status);
        Assert.DoesNotContain("secret", outcomes["bug"].Message);
        Assert.Single(_unexpected);
    }

    [Fact]
    public void Loops_unknown_dependencies_and_duplicate_keys_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => WorkflowEngine.InOrder([Step("a", ["b"]), Step("b", ["a"])]));
        Assert.Throws<ArgumentException>(() => WorkflowEngine.InOrder([Step("a", ["missing"])]));
        Assert.Throws<ArgumentException>(() => WorkflowEngine.InOrder([Step("a"), Step("a")]));
    }

    [Theory]
    [InlineData(RunStatus.Succeeded, StepStatus.Succeeded, StepStatus.Skipped)]
    [InlineData(RunStatus.PartlySucceeded, StepStatus.Succeeded, StepStatus.Failed)]
    [InlineData(RunStatus.PartlySucceeded, StepStatus.Partial, StepStatus.Skipped)]
    [InlineData(RunStatus.Failed, StepStatus.Failed, StepStatus.Skipped)]
    public void The_run_status_follows_from_its_steps(RunStatus expected, params StepStatus[] steps) =>
        Assert.Equal(expected, OrchestrationService.Overall(steps));
}

public sealed class ClassAnalysisTests
{
    private static readonly MasteryTopic Algebra = new(Guid.NewGuid(), "Algebra", 1), Number = new(Guid.NewGuid(), "Number", 0);
    private static readonly Guid Ada = Guid.NewGuid(), Bayo = Guid.NewGuid(), Chidi = Guid.NewGuid();
    private static readonly Dictionary<Guid, string> Codes = new() { [Ada] = "S-101", [Bayo] = "S-102", [Chidi] = "S-103" };

    /// <summary>CA: Algebra /10 and Number /10. Exam: Algebra /10 and one section with no topic.</summary>
    private static MasteryInput Input()
    {
        var ca = new MasteryAssessment(Guid.NewGuid(), "First CA", AssessmentKind.TermComponent, new DateOnly(2026, 10, 1));
        var exam = new MasteryAssessment(Guid.NewGuid(), "Exam", AssessmentKind.TermComponent, new DateOnly(2026, 12, 1));
        MasterySection caAlgebra = new(Guid.NewGuid(), ca.Id, Algebra.Id, 10), caNumber = new(Guid.NewGuid(), ca.Id, Number.Id, 10),
            examAlgebra = new(Guid.NewGuid(), exam.Id, Algebra.Id, 10), examOther = new(Guid.NewGuid(), exam.Id, null, 10);
        return new MasteryInput([Number, Algebra], [Ada, Bayo, Chidi], [exam, ca], [caAlgebra, caNumber, examAlgebra, examOther],
        [
            new(caAlgebra.Id, Ada, 2), new(examAlgebra.Id, Ada, 3), new(caNumber.Id, Ada, 4),
            new(caAlgebra.Id, Bayo, 6), new(examAlgebra.Id, Bayo, 8), new(caNumber.Id, Bayo, 9),
            new(caAlgebra.Id, Chidi, 4), new(caNumber.Id, Chidi, 8),
        ], 50m);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), InterventionEvidence.Json);

    [Fact]
    public void Performance_figures_are_computed_by_code()
    {
        var input = Input();
        var figures = PerformanceCalculator.Calculate("JSS 2A", "Mathematics", "First term", input, MasteryCalculator.Calculate(input));

        // Algebra: Ada 5/20 = 25, Bayo 14/20 = 70, Chidi 4/10 = 40 (absent from the exam).
        var algebra = figures.TopicsWeakestFirst[0];
        Assert.Equal(new TopicPerformance("Algebra", 45m, 40m, 25m, 70m, 45m, 3, 2, 1), algebra);
        // CA: 6/20, 15/20, 12/20 = 30, 75, 60. The exam's untagged section has no scores.
        Assert.Equal(new AssessmentPerformance("A1", "term", 55m, 3), figures.AssessmentsInOrder[0]);
        Assert.Equal(new AssessmentPerformance("A2", "term", 55m, 2), figures.AssessmentsInOrder[1]);
        Assert.Equal(25m, figures.PointsBetweenWeakestAndStrongestTopic);
    }

    [Fact]
    public void Gaps_name_the_spread_the_evidence_strength_and_who_comes_first()
    {
        var gaps = GapDetector.Detect("JSS 2A", "Mathematics", "First term", 50m, MasteryCalculator.Calculate(Input()), Codes);

        Assert.Equal(["Algebra", "Number"], gaps.Gaps.Select(g => g.Topic));
        Assert.Equal(("whole class", "good", 2), (gaps.Gaps[0].Spread, gaps.Gaps[0].EvidenceStrength, gaps.Gaps[0].StudentsBelowThreshold));
        Assert.Equal(("individual", "limited"), (gaps.Gaps[1].Spread, gaps.Gaps[1].EvidenceStrength));
        Assert.Equal(["S-101", "S-103"], gaps.PriorityStudents); // Ada has two gaps, Chidi one.
    }

    [Fact]
    public void The_structure_check_finds_untagged_sections_and_thin_topics_and_sends_no_ids()
    {
        var check = AssessmentStructureChecker.Check("Mathematics", Input());

        Assert.Equal("A2-2", Assert.Single(check.Unmapped).Section);
        Assert.Contains(check.Issues, i => i.StartsWith("Exam: 1 of 2 sections have no topic"));
        Assert.Contains(check.Issues, i => i.StartsWith("Number: tested in only 1 assessment"));
        Assert.DoesNotContain(check.Assessments[0].Sections[0].SectionId.ToString(), Json(check.ForModel()));
    }

    [Fact]
    public void A_topic_may_be_suggested_only_for_an_untagged_section_and_from_the_subjects_topics()
    {
        var check = AssessmentStructureChecker.Check("Mathematics", Input());
        AssessmentAdvice Advice(params TopicSuggestion[] s) => new("One section has no topic.", s, "The questions were not seen.");

        Assert.Empty(AssessmentStructureChecker.CheckAdvice(Advice(new TopicSuggestion("A2-2", "Number", "Same position as in the CA.")), check));
        Assert.Empty(AssessmentStructureChecker.CheckAdvice(Advice(), check));
        Assert.NotEmpty(AssessmentStructureChecker.CheckAdvice(Advice(new TopicSuggestion("A1-1", "Number", "x")), check));
        Assert.NotEmpty(AssessmentStructureChecker.CheckAdvice(Advice(new TopicSuggestion("A2-2", "Geometry", "x")), check));
    }

    private static AnalysisReport Report(string observation = "Two students need support.", string evidence = "Class average 45%.", string topic = "Algebra") =>
        new("Algebra is the weakest topic.", [new AnalysisPoint(topic, observation, evidence, "Look at 3 scripts.")], "Marks do not show why.");

    private static List<string> Check(AnalysisReport report, bool noCause = false) =>
        AnalysisReportValidator.Check(report, ["Algebra"], """{"average":45.4,"lowest":25,"students":2,"changePoints":12.5}""", noCause);

    [Fact]
    public void A_report_may_quote_or_round_given_numbers_but_not_calculate_new_ones()
    {
        Assert.Empty(Check(Report(evidence: "Class average 45.4%, or about 45%, lowest 25%.")));
        var error = Assert.Single(Check(Report(evidence: "The gap to the lowest is 20.4 points.")));
        Assert.Contains("20.4", error);
    }

    [Fact]
    public void Field_names_from_the_input_are_rejected() =>
        Assert.Contains("averagePercent", Assert.Single(Check(Report(evidence: "averagePercent 45.4"))));

    [Theory]
    [InlineData("They are lazy.")]
    [InlineData("They will fail the exam.")]
    [InlineData("They are below average.")]
    public void Labels_and_predictions_are_rejected(string observation) => Assert.NotEmpty(Check(Report(observation)));

    [Fact]
    public void Unknown_topics_and_uncited_evidence_are_rejected()
    {
        Assert.NotEmpty(Check(Report(topic: "Geometry")));
        Assert.NotEmpty(Check(Report(evidence: "It is low.")));
    }

    [Theory]
    [InlineData("The support led to an increase.")]
    [InlineData("Scores rose because of the sessions.")]
    [InlineData("The intervention worked.")]
    public void Progress_monitoring_may_not_claim_a_cause(string observation)
    {
        Assert.NotEmpty(Check(Report(observation), noCause: true));
        Assert.Empty(Check(Report("The measured change is 12.5 points."), noCause: true));
    }
}

public sealed class LearningPathTests
{
    private static readonly MasteryTopic Number = new(Guid.NewGuid(), "Number", 0), Algebra = new(Guid.NewGuid(), "Algebra", 1),
        Geometry = new(Guid.NewGuid(), "Geometry", 2), Data = new(Guid.NewGuid(), "Statistics", 3);

    private static TopicMastery Topic(MasteryTopic t, decimal percent) =>
        new(t.Id, percent, 100, percent, 2, MasteryCalculator.LevelFor(percent, 50m), false, []);

    internal static readonly LearningPathInput Input = new("JSS 2", "Mathematics", "First term", 50m, [new("Algebra", 37.8m, 2, false)], ["Number"],
        [new(1, "Algebra", "building"), new(2, "Algebra", "stretch")]);

    internal static LearningPathContent Content() => new("Two weeks of Algebra practice.",
        Input.Weeks.Select(w => new PathWeek(w.Week, w.Topic, w.Difficulty, "Can simplify expressions.", ["Use bottle tops for x"],
            ["Simplify 3a + a.", "Simplify 4y - y."], ["Class textbook"], "Get 4 of 5 right.")).ToList(),
        "Marks do not show the working.");

    [Fact]
    public void Code_plans_the_three_weakest_topics_in_teaching_order_with_one_difficulty_step_each()
    {
        var (gaps, weeks) = LearningPathPlanner.Plan(
            new StudentMastery(Guid.NewGuid(), [Topic(Number, 45), Topic(Algebra, 20), Topic(Geometry, 48), Topic(Data, 30)]), [Number, Algebra, Geometry, Data]);

        Assert.Equal(["Number", "Algebra", "Statistics"], gaps.Select(g => g.Topic));
        Assert.Equal(
            [new(1, "Number", "building"), new(2, "Number", "stretch"), new(3, "Algebra", "foundation"), new(4, "Algebra", "building"), new(5, "Statistics", "building"), new(6, "Statistics", "stretch")],
            weeks);
    }

    [Theory]
    [InlineData("2026-12-26", "2026-12-28")] // Saturday
    [InlineData("2026-12-28", "2027-01-04")] // Monday: the next one, so there is time to review
    [InlineData("2026-12-27", "2026-12-28")] // Sunday
    public void A_path_starts_on_the_next_monday(string today, string start) =>
        Assert.Equal(DateOnly.Parse(start), LearningPathPlanner.StartDate(DateOnly.Parse(today)));

    [Fact]
    public void A_path_that_follows_the_plan_passes() => Assert.Empty(LearningPathValidator.Check(Content(), Input));

    [Fact]
    public void The_agent_cannot_change_the_plan()
    {
        var content = Content();
        Assert.NotEmpty(LearningPathValidator.Check(content with { Weeks = [content.Weeks[0]] }, Input));
        Assert.NotEmpty(LearningPathValidator.Check(content with { Weeks = [content.Weeks[0], content.Weeks[1] with { Difficulty = "foundation" }] }, Input));
        Assert.NotEmpty(LearningPathValidator.Check(content with { Weeks = [content.Weeks[0] with { Topic = "Geometry" }, content.Weeks[1]] }, Input));
    }

    [Theory]
    [InlineData("https://example.com/algebra")]
    [InlineData("Pay for extra lessons")]
    public void Links_and_paid_help_are_rejected(string resource)
    {
        var content = Content();
        Assert.NotEmpty(LearningPathValidator.Check(content with { Weeks = [content.Weeks[0] with { Resources = [resource] }, content.Weeks[1]] }, Input));
    }

    [Fact]
    public void Labels_comparisons_and_predictions_are_rejected()
    {
        Assert.NotEmpty(LearningPathValidator.Check(Content() with { Summary = "For a slow learner." }, Input));
        Assert.NotEmpty(LearningPathValidator.Check(Content() with { Summary = "Catch up with your classmates." }, Input));
        Assert.NotEmpty(LearningPathValidator.Check(Content() with { Summary = "You will pass." }, Input));
    }

    [Fact]
    public async Task A_busy_model_falls_back_and_a_rejected_reply_gets_one_repair()
    {
        var primary = new ScriptedChatClient().Throw(new FakeHttpException(503));
        var backup = new ScriptedChatClient().Reply("not json").Reply(JsonSerializer.Serialize(Content(), InterventionEvidence.Json));

        var call = await new AgentRunner(new FixedProvider(primary, fallback: backup)).RunAsync(
            PromptLibrary.Load(PromptLibrary.LearningPathV1), "input", raw => LearningPathValidator.Validate(raw, Input), CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Succeeded, call.Status);
        Assert.Equal(("backup-model", "test-model", 3), (call.Model, call.FallbackFromModel, call.Attempts));
    }
}
