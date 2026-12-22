using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Insights;

namespace ResultGen.UnitTests;

/// <summary>A chat client that replays scripted replies (or throws/hangs) and records what it was sent.</summary>
internal sealed class ScriptedChatClient : IChatClient
{
    private readonly Queue<Func<CancellationToken, Task<ChatResponse>>> _replies = new();

    public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];

    public ScriptedChatClient Reply(string text, long input = 100, long output = 50)
    {
        _replies.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        }));
        return this;
    }

    public ScriptedChatClient Hang()
    {
        _replies.Enqueue(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });
        return this;
    }

    public ScriptedChatClient Throw(Exception ex)
    {
        _replies.Enqueue(_ => Task.FromException<ChatResponse>(ex));
        return this;
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
    {
        Calls.Add(messages.ToList());
        return _replies.Dequeue()(ct);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

internal sealed class FixedProvider(
    IChatClient client, int timeoutSeconds = 30, IChatClient? fallback = null, int fallbackTimeoutSeconds = 30) : IAiModelProvider
{
    public bool IsConfigured => true;
    public AiSettings Settings { get; } = new("test-model", timeoutSeconds,
        FallbackModel: fallback is null ? null : "backup-model", FallbackTimeoutSeconds: fallbackTimeoutSeconds);
    public IChatClient? Client => client;
    public IChatClient? FallbackClient => fallback;
}

/// <summary>Like System.ClientModel's ClientResultException: an int Status the runner reads by name.</summary>
internal sealed class FakeHttpException(int status) : Exception("provider said no")
{
    public int Status => status;
}

public sealed class AiAgentTests
{
    // ---- Contract fixtures ----

    internal static readonly TeacherInterventionInput Input = new(
        "JSS 2A", "Mathematics", "2026/2027 First term", 50m, 20,
        [new("Algebra", 58.2m, 20, 4), new("Geometry", 66.0m, 20, 1)],
        [
            new("Algebra", [new("S-104", 31.0m, 2, false), new("S-117", 38.5m, 2, false), new("S-120", 44.0m, 1, true)]),
            new("Geometry", [new("S-109", 47.5m, 2, false)]),
        ]);

    internal static InterventionPlan ValidPlan() => new(
        "Four students have Algebra mastery below 50%; one student needs Geometry support.",
        [
            new InterventionItem(
                "Algebra small-group catch-up",
                "Algebra",
                ["S-104", "S-117", "S-120"],
                "small-group",
                ["Worked examples on simplifying expressions", "Pair practice with substitution cards"],
                3,
                "10-mark Algebra diagnostic quiz in week 3",
                "S-104 (31.0%) and S-117 (38.5%) are below 50% from 2 assessments; S-120 (44.0%) rests on 1 assessment.",
                "medium"),
        ],
        "Scores show what was answered, not why; S-120's evidence is a single assessment.");

    private static string Json(object value) => JsonSerializer.Serialize(value, InterventionPlanValidator.Json);

    [Fact]
    public void A_valid_plan_passes()
    {
        var result = InterventionPlanValidator.Validate(Json(ValidPlan()), Input);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void A_code_fenced_reply_is_accepted()
    {
        var result = InterventionPlanValidator.Validate("```json\n" + Json(ValidPlan()) + "\n```", Input);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData("<thought>The user wants interventions for Algebra...</thought>\n{0}")]
    [InlineData("<thought>Plan: group S-104 with S-117.</thought>```json\n{0}\n```")]
    [InlineData("Here is the plan:\n{0}\nHope this helps.")]
    public void Thinking_blocks_and_surrounding_text_are_removed_before_validation(string template)
    {
        var result = InterventionPlanValidator.Validate(template.Replace("{0}", Json(ValidPlan())), Input);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sure! Here are some ideas: ...")]
    [InlineData("{\"summary\": \"cut off")]
    public void Invalid_json_is_rejected(string raw)
    {
        var result = InterventionPlanValidator.Validate(raw, Input);

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void An_unknown_student_is_rejected()
    {
        var plan = ValidPlan() with { Interventions = [ValidPlan().Interventions[0] with { TargetStudents = ["S-104", "S-999"] }] };

        var result = InterventionPlanValidator.Validate(Json(plan), Input);

        Assert.Contains(result.Errors, e => e.Contains("S-999"));
    }

    [Fact]
    public void A_real_name_in_target_students_is_rejected()
    {
        var plan = ValidPlan() with { Interventions = [ValidPlan().Interventions[0] with { TargetStudents = ["Chioma Garba"] }] };

        Assert.False(InterventionPlanValidator.Validate(Json(plan), Input).IsValid);
    }

    [Fact]
    public void An_unknown_topic_is_rejected()
    {
        var plan = ValidPlan() with { Interventions = [ValidPlan().Interventions[0] with { TargetTopic = "Trigonometry" }] };

        var result = InterventionPlanValidator.Validate(Json(plan), Input);

        Assert.Contains(result.Errors, e => e.Contains("Trigonometry"));
    }

    [Theory]
    [InlineData("These lazy students need pushing.")]
    [InlineData("A slow learner group")]
    [InlineData("They are WEAK STUDENTS in algebra")]
    [InlineData("Some children are not intelligent enough")]
    public void Labelling_phrases_are_rejected(string text)
    {
        var plan = ValidPlan() with { Summary = text };

        var result = InterventionPlanValidator.Validate(Json(plan), Input);

        Assert.Contains(result.Errors, e => e.Contains("labels children"));
    }

    [Fact]
    public void Words_that_only_contain_a_banned_word_are_allowed()
    {
        // "dull" is banned, "dullness" of a worksheet is not a label of a child; "Slowly" is not "slow learner".
        var plan = ValidPlan() with { Summary = "Work slowly through examples; avoid the dullness of repetitive drills." };

        Assert.True(InterventionPlanValidator.Validate(Json(plan), Input).IsValid);
    }

    [Fact]
    public void Too_many_interventions_are_rejected()
    {
        var item = ValidPlan().Interventions[0];
        var plan = ValidPlan() with { Interventions = Enumerable.Repeat(item, 6).ToList() };

        Assert.Contains(InterventionPlanValidator.Validate(Json(plan), Input).Errors, e => e.Contains("1 to 5"));
    }

    [Fact]
    public void No_interventions_are_rejected()
    {
        var plan = ValidPlan() with { Interventions = [] };

        Assert.False(InterventionPlanValidator.Validate(Json(plan), Input).IsValid);
    }

    [Fact]
    public void A_missing_or_uncited_rationale_is_rejected()
    {
        var item = ValidPlan().Interventions[0];
        var missing = ValidPlan() with { Interventions = [item with { Rationale = "" }] };
        var uncited = ValidPlan() with { Interventions = [item with { Rationale = "They struggle with algebra." }] };

        Assert.Contains(InterventionPlanValidator.Validate(Json(missing), Input).Errors, e => e.Contains("rationale is required"));
        Assert.Contains(InterventionPlanValidator.Validate(Json(uncited), Input).Errors, e => e.Contains("cite the evidence"));
    }

    [Fact]
    public void Out_of_range_fields_are_rejected()
    {
        var item = ValidPlan().Interventions[0];
        var plan = ValidPlan() with
        {
            Summary = new string('x', 601),
            Interventions = [item with { DurationWeeks = 7, Grouping = "team", Confidence = "certain", Activities = [] }],
        };

        var errors = InterventionPlanValidator.Validate(Json(plan), Input).Errors;

        Assert.Contains(errors, e => e.StartsWith("summary must be at most 600"));
        Assert.Contains(errors, e => e.Contains("durationWeeks"));
        Assert.Contains(errors, e => e.Contains("grouping"));
        Assert.Contains(errors, e => e.Contains("confidence"));
        Assert.Contains(errors, e => e.Contains("activities"));
    }

    [Fact]
    public void Small_group_work_needs_target_students()
    {
        var plan = ValidPlan() with { Interventions = [ValidPlan().Interventions[0] with { TargetStudents = [] }] };

        Assert.Contains(InterventionPlanValidator.Validate(Json(plan), Input).Errors, e => e.Contains("targetStudents is required"));
    }

    // ---- Pseudonymisation ----

    [Fact]
    public void The_prompt_contains_pseudonyms_and_never_names_or_admission_numbers()
    {
        var topic = new MasteryTopic(Guid.NewGuid(), "Algebra", 1);
        var assessment = new MasteryAssessment(Guid.NewGuid(), "First term CA", AssessmentKind.TermComponent, null);
        var section = new MasterySection(Guid.NewGuid(), assessment.Id, topic.Id, 10);
        var students = new[]
        {
            (Id: Guid.NewGuid(), Name: "Chioma Garba", Admission: "GFC/2026/001", Code: "S-101"),
            (Id: Guid.NewGuid(), Name: "Musa Nwankwo", Admission: "GFC/2026/031", Code: "S-131"),
        };
        var result = MasteryCalculator.Calculate(new MasteryInput([topic], students.Select(s => s.Id).ToList(), [assessment], [section],
            [new(section.Id, students[0].Id, 2), new(section.Id, students[1].Id, 3)], 50m));

        var input = InterventionEvidence.Build("JSS 2A", "Mathematics", "2026/2027 First term", 50m, result, students.ToDictionary(s => s.Id, s => s.Code));
        var prompt = InterventionEvidence.UserPrompt(input);

        Assert.Contains("S-101", prompt);
        Assert.Contains("S-131", prompt);
        foreach (var s in students)
        {
            foreach (var part in s.Name.Split(' ')) Assert.DoesNotContain(part, prompt, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(s.Admission, prompt);
            Assert.DoesNotContain(s.Id.ToString(), prompt);
        }
    }

    [Fact]
    public void The_input_lists_only_students_below_the_threshold_weakest_first()
    {
        var topic = new MasteryTopic(Guid.NewGuid(), "Algebra", 1);
        var assessment = new MasteryAssessment(Guid.NewGuid(), "CA", AssessmentKind.TermComponent, null);
        var section = new MasterySection(Guid.NewGuid(), assessment.Id, topic.Id, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var result = MasteryCalculator.Calculate(new MasteryInput([topic], [a, b, c], [assessment], [section],
            [new(section.Id, a, 4), new(section.Id, b, 2), new(section.Id, c, 9)], 50m));

        var input = InterventionEvidence.Build("JSS 2A", "Mathematics", "T", 50m, result,
            new Dictionary<Guid, string> { [a] = "S-1", [b] = "S-2", [c] = "S-3" });

        var weak = Assert.Single(input.WeakTopics);
        Assert.Equal(["S-2", "S-1"], weak.StudentsBelowThreshold.Select(s => s.Student));
        Assert.True(weak.StudentsBelowThreshold.All(s => s.LimitedEvidence));
        Assert.Equal(3, input.ClassSize);
    }

    [Fact]
    public void The_v1_prompt_is_embedded_and_states_the_rules()
    {
        var prompt = PromptLibrary.Load(PromptLibrary.TeacherInterventionV1);

        Assert.Contains("never see names", prompt);
        Assert.Contains("\"targetStudents\"", prompt);
        Assert.Contains("slow learner", prompt);
    }

    // ---- Runner: repair, timeout, errors ----

    private static (TeacherInterventionInput, Func<string?, (InterventionPlan?, IReadOnlyList<string>)>) Validator() =>
        (Input, raw =>
        {
            var r = InterventionPlanValidator.Validate(raw, Input);
            return (r.Plan, r.Errors);
        });

    [Fact]
    public async Task A_valid_first_reply_succeeds_with_token_counts()
    {
        var client = new ScriptedChatClient().Reply(Json(ValidPlan()), 1200, 300);
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(client)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(1200, result.InputTokens);
        Assert.Equal(300, result.OutputTokens);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task Invalid_output_is_repaired_once_with_the_validation_errors()
    {
        var client = new ScriptedChatClient().Reply("not json", 100, 10).Reply(Json(ValidPlan()), 150, 200);
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(client)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Equal(2, result.Attempts);
        Assert.Equal(250, result.InputTokens);
        Assert.Equal(210, result.OutputTokens);
        var repair = client.Calls[1];
        Assert.Equal(4, repair.Count);
        Assert.Contains("rejected by the validator", repair[^1].Text);
    }

    [Fact]
    public async Task Output_still_invalid_after_the_repair_fails_as_invalid_output()
    {
        var bad = Json(ValidPlan() with { Summary = "These lazy pupils" });
        var client = new ScriptedChatClient().Reply(bad).Reply(bad);
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(client)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.InvalidOutput, result.Status);
        Assert.Null(result.Value);
        Assert.Equal(2, result.Attempts);
        Assert.Contains("labels children", result.Error);
    }

    [Fact]
    public async Task A_slow_model_times_out()
    {
        var client = new ScriptedChatClient().Hang();
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(client, timeoutSeconds: 1)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Timeout, result.Status);
        Assert.Null(result.Value);
        Assert.InRange(result.LatencyMs, 900, 10_000);
    }

    [Fact]
    public async Task A_provider_error_is_reported_without_its_message()
    {
        var client = new ScriptedChatClient().Throw(new HttpRequestException("secret-looking details"));
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(client)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Error, result.Status);
        Assert.Equal("HttpRequestException", result.Error);
    }

    // ---- Model fallback (ADR-0011) ----

    [Theory]
    [InlineData(503)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task A_busy_primary_falls_back_once_and_records_both_models(int status)
    {
        var primary = new ScriptedChatClient().Throw(new FakeHttpException(status));
        var backup = new ScriptedChatClient().Reply(Json(ValidPlan()), 800, 400);
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(primary, fallback: backup)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Equal("backup-model", result.Model);
        Assert.Equal("test-model", result.FallbackFromModel);
        Assert.True(result.FallbackUsed);
        Assert.Equal(2, result.Attempts);
        Assert.Equal(800, result.InputTokens);
        Assert.Null(result.Error);
        Assert.Single(backup.Calls);
        Assert.Equal(2, backup.Calls[0].Count);
    }

    [Fact]
    public async Task A_slow_primary_falls_back_within_the_total_time_limit()
    {
        var primary = new ScriptedChatClient().Hang();
        var backup = new ScriptedChatClient().Reply(Json(ValidPlan()));
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(primary, timeoutSeconds: 1, fallback: backup, fallbackTimeoutSeconds: 1))
            .RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Equal("backup-model", result.Model);
        Assert.InRange(result.LatencyMs, 900, 10_000);
    }

    [Fact]
    public async Task A_busy_primary_without_a_fallback_gives_a_clear_error()
    {
        var primary = new ScriptedChatClient().Throw(new FakeHttpException(503));
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(primary)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Error, result.Status);
        Assert.Equal("test-model", result.Model);
        Assert.False(result.FallbackUsed);
        Assert.Equal("FakeHttpException (HTTP 503) No fallback model is configured (AI:FallbackModel).", result.Error);
    }

    [Fact]
    public async Task When_both_models_fail_the_result_names_both_and_has_no_plan()
    {
        var primary = new ScriptedChatClient().Throw(new FakeHttpException(503));
        var backup = new ScriptedChatClient().Throw(new FakeHttpException(503));
        var (_, validate) = Validator();

        var result = await new AgentRunner(new FixedProvider(primary, fallback: backup)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.Error, result.Status);
        Assert.Null(result.Value);
        Assert.Equal("backup-model", result.Model);
        Assert.Equal("test-model", result.FallbackFromModel);
        Assert.Contains("test-model: FakeHttpException (HTTP 503)", result.Error);
        Assert.Contains("Fallback backup-model: FakeHttpException (HTTP 503)", result.Error);
    }

    [Fact]
    public async Task Invalid_output_or_a_client_error_does_not_fall_back()
    {
        var bad = Json(ValidPlan() with { Summary = "These lazy pupils" });
        var invalidPrimary = new ScriptedChatClient().Reply(bad).Reply(bad);
        var badRequestPrimary = new ScriptedChatClient().Throw(new FakeHttpException(400));
        var backup = new ScriptedChatClient();
        var (_, validate) = Validator();

        var invalid = await new AgentRunner(new FixedProvider(invalidPrimary, fallback: backup)).RunAsync("system", "user", validate, CancellationToken.None);
        var badRequest = await new AgentRunner(new FixedProvider(badRequestPrimary, fallback: backup)).RunAsync("system", "user", validate, CancellationToken.None);

        Assert.Equal(AiExecutionStatus.InvalidOutput, invalid.Status);
        Assert.Equal(AiExecutionStatus.Error, badRequest.Status);
        Assert.Equal("FakeHttpException (HTTP 400)", badRequest.Error);
        Assert.Empty(backup.Calls);
    }

    [Fact]
    public void The_rate_limiter_allows_n_per_minute_per_school()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-21T10:00:00Z"));
        var limiter = new AiRateLimiter(clock);
        var school = Guid.NewGuid();
        var other = Guid.NewGuid();

        Assert.True(limiter.TryAcquire(school, 2));
        Assert.True(limiter.TryAcquire(school, 2));
        Assert.False(limiter.TryAcquire(school, 2));
        Assert.True(limiter.TryAcquire(other, 2));

        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(limiter.TryAcquire(school, 2));
    }
}
