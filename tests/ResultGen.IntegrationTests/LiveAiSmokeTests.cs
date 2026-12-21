using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using ResultGen.Core.Ai;
using ResultGen.Infrastructure.Ai;
using Xunit.Abstractions;

namespace ResultGen.IntegrationTests;

/// <summary>A [Fact] that runs only when AI:Gemini:ApiKey is set in the API's user-secrets. It calls the real model.</summary>
public sealed class LiveAiFactAttribute : FactAttribute
{
    public LiveAiFactAttribute()
    {
        if (!LiveAi.IsConfigured)
        {
            Skip = "Live AI test skipped: set AI:Gemini:ApiKey with dotnet user-secrets to run it against the real model.";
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

        output.WriteLine($"model={provider.Settings.Model} status={result.Status} attempts={result.Attempts} " +
                         $"latencyMs={result.LatencyMs} inputTokens={result.InputTokens} outputTokens={result.OutputTokens} error={result.Error}");
        Assert.Equal(AiExecutionStatus.Succeeded, result.Status);
        Assert.Contains(result.Value!.Interventions, i => i.TargetTopic == "Algebra");
        output.WriteLine(JsonSerializer.Serialize(result.Value, new JsonSerializerOptions(InterventionPlanValidator.Json) { WriteIndented = true }));
    }

    [Fact]
    public void The_five_saved_evaluation_cases_are_valid_inputs()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "AiEvals"), "*.json").Order().ToList();

        Assert.Equal(5, files.Count);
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
