using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using ResultGen.Core.Ai;
using ResultGen.Infrastructure.Ai;
using Xunit.Abstractions;

namespace ResultGen.IntegrationTests;

/// <summary>A [Fact] that calls the real model. Opt-in: it runs only when the environment variable
/// RUN_LIVE_AI_TESTS=1 is set AND AI:Gemini:ApiKey is in the API's user-secrets, so the normal test run never
/// uses the internet (or the AI quota).</summary>
public sealed class LiveAiFactAttribute : FactAttribute
{
    public LiveAiFactAttribute()
    {
        if (!LiveAi.Requested)
        {
            Skip = "Live AI test is opt-in: set RUN_LIVE_AI_TESTS=1 to call the real model.";
        }
        else if (!LiveAi.IsConfigured)
        {
            Skip = "Live AI test skipped: RUN_LIVE_AI_TESTS=1 but AI:Gemini:ApiKey is not set in user-secrets.";
        }
    }
}

internal static class LiveAi
{
    private static readonly Lazy<IConfiguration> Config = new(() => new ConfigurationBuilder()
        .AddUserSecrets<Program>(optional: true)
        .AddEnvironmentVariables()
        .Build());

    public static IConfiguration Configuration => Config.Value;

    public static bool Requested => Environment.GetEnvironmentVariable("RUN_LIVE_AI_TESTS") == "1";

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(Configuration["AI:Gemini:ApiKey"]);
}

/// <summary>
/// One real call to the configured model with saved evaluation case 01 (fictional pseudonyms only). Proves the
/// connection, the prompt, the JSON contract and the validator work end to end. The full set of 5 cases is for
/// the Day 6 evaluation.
/// </summary>
public sealed class LiveAiSmokeTests(ITestOutputHelper output)
{
    [LiveAiFact]
    public async Task The_real_model_returns_a_valid_plan_for_eval_case_01()
    {
        var input = LoadCase("01-algebra-small-group.json");
        using var provider = new GeminiModelProvider(LiveAi.Configuration);
        Assert.True(provider.IsConfigured);

        var result = await new AgentRunner(provider).RunAsync(
            PromptLibrary.Load(PromptLibrary.TeacherInterventionV1),
            InterventionEvidence.UserPrompt(input),
            raw =>
            {
                var validation = InterventionPlanValidator.Validate(raw, input);
                return (validation.Plan, validation.Errors);
            },
            CancellationToken.None);

        output.WriteLine($"answeredBy={result.Model} fallbackFrom={result.FallbackFromModel ?? "-"} status={result.Status} attempts={result.Attempts} " +
                         $"latencyMs={result.LatencyMs} inputTokens={result.InputTokens} outputTokens={result.OutputTokens} error={result.Error}");
        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Contains(result.Value!.Interventions, i => i.TargetTopic == "Algebra");
        output.WriteLine(JsonSerializer.Serialize(result.Value, new JsonSerializerOptions(InterventionPlanValidator.Json) { WriteIndented = true }));
    }

    /// <summary>One real call to the Parent Insight agent with a fictional, anonymous child (no name, school or
    /// class letter: only "JSS 2", as the real service sends).</summary>
    [LiveAiFact]
    public async Task The_real_model_returns_a_valid_parent_report()
    {
        var input = new ParentInsightInput(
            "JSS 2", "2026/2027 First term",
            [new("Mathematics", 58m, "C"), new("English Language", 71m, "A"), new("Basic Science", 64m, "B")],
            64.3m,
            [new("English Language", "Comprehension", 82m, 2), new("Basic Science", "Living Things", 75m, 2)],
            [new("Mathematics", "Algebra", 31m, 3)],
            [new("Mathematics", "Algebra", "A small catch-up group in Algebra for 3 weeks, with short practice in class.")]);
        using var provider = new GeminiModelProvider(LiveAi.Configuration);
        Assert.True(provider.IsConfigured);

        var result = await new AgentRunner(provider).RunAsync(
            PromptLibrary.Load(PromptLibrary.ParentInsightV1),
            ParentReportService.UserPrompt(input),
            raw =>
            {
                var validation = ParentReportValidator.Validate(raw, input);
                return (validation.Report, validation.Errors);
            },
            CancellationToken.None);

        output.WriteLine($"answeredBy={result.Model} fallbackFrom={result.FallbackFromModel ?? "-"} status={result.Status} attempts={result.Attempts} " +
                         $"latencyMs={result.LatencyMs} inputTokens={result.InputTokens} outputTokens={result.OutputTokens} error={result.Error}");
        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        output.WriteLine(JsonSerializer.Serialize(result.Value, new JsonSerializerOptions(InterventionPlanValidator.Json) { WriteIndented = true }));
    }

    /// <summary>One real call with the fictional printed sheet of the demo.</summary>
    [LiveAiFact]
    public async Task The_real_model_reads_the_fictional_printed_sheet()
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "AiEvals", "jss2b-maths-ca.pdf"));
        using var provider = new GeminiModelProvider(LiveAi.Configuration);
        var result = await new AgentRunner(provider).RunWithPictureAsync(
            PromptLibrary.Load(PromptLibrary.SheetReaderV1), "Score columns, in order:\n1. Number (10)\n2. Algebra (10)\n3. Geometry (10)\n4. Statistics (10)",
            new Microsoft.Extensions.AI.DataContent(file, "application/pdf"), raw => Core.Scans.SheetReader.Validate(raw, 4), CancellationToken.None, provider.Settings.Background);

        output.WriteLine($"answeredBy={result.Model} status={result.Status} latencyMs={result.LatencyMs} error={result.Error}");
        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Equal(15, result.Value!.Rows!.Count);
        Assert.Equal(("GFC/2026/036", "1.5", "4", "6.5", "9"),
            (result.Value.Rows[0].AdmissionNumber, result.Value.Rows[0].Cells![0].Text, result.Value.Rows[0].Cells![1].Text, result.Value.Rows[0].Cells![2].Text, result.Value.Rows[0].Cells![3].Text));
    }

    [Fact]
    public void The_saved_teacher_evaluation_cases_are_valid_inputs()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "AiEvals"), "*.json").Order().ToList();

        Assert.Equal(6, files.Count);
        foreach (var file in files)
        {
            var input = LoadCase(Path.GetFileName(file));
            Assert.NotEmpty(input.WeakTopics);
            Assert.All(input.AllPseudonyms(), code => Assert.Matches(@"^S-\d+$", code));
        }
    }

    private static TeacherInterventionInput LoadCase(string fileName)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AiEvals", fileName)))!;
        return node["input"].Deserialize<TeacherInterventionInput>(InterventionPlanValidator.Json)!;
    }
}

public sealed class ParentEvaluationCaseTests
{
    [Fact]
    public void The_saved_parent_evaluation_cases_are_valid_inputs_without_names()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "AiEvals", "parent"), "*.json").Order().ToList();

        Assert.Equal(4, files.Count);
        foreach (var file in files)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
            var input = node["input"].Deserialize<ParentInsightInput>(InterventionPlanValidator.Json)!;
            Assert.NotEmpty(input.Subjects);
            Assert.Matches(@"^JSS \d$", input.ClassLevel);
            Assert.DoesNotMatch(@"S-\d+", node["input"]!.ToJsonString());
        }
    }
}
