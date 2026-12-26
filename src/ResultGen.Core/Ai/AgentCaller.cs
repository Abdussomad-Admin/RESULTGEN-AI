using Microsoft.Extensions.AI;
using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

/// <summary>Calls an agent with the background time limits and logs the call in AIExecutions (NFR-6), successful or not.</summary>
public sealed class AgentCaller(IResultGenDbContext db, ITenantContext tenant, IAiModelProvider ai, AgentRunner runner, TimeProvider clock)
{
    internal async Task<AgentCallResult<T>> CallAsync<T>(
        string agent, string promptVersion, string userPrompt, Func<string?, (T? Value, IReadOnlyList<string> Errors)> validate, CancellationToken ct, DataContent? picture = null) where T : class
    {
        if (!ai.IsConfigured) throw new ServiceUnavailableException("AI is not configured. Ask the administrator to set the Gemini API key.");
        var call = picture is null
            ? await runner.RunAsync(PromptLibrary.Load(promptVersion), userPrompt, validate, ct, ai.Settings.Background)
            : await runner.RunWithPictureAsync(PromptLibrary.Load(promptVersion), userPrompt, picture, validate, ct, ai.Settings.Background);
        db.AIExecutions.Add(new AIExecution
        {
            Agent = agent, PromptVersion = promptVersion, Model = call.Model, FallbackFromModel = call.FallbackFromModel,
            InputTokens = call.InputTokens, OutputTokens = call.OutputTokens, LatencyMs = call.LatencyMs, Attempts = call.Attempts,
            Status = call.Status, Error = call.Error, RequestedByUserId = tenant.UserId, CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(ct);
        return call;
    }

    internal static string Problem(AiExecutionStatus status) => status switch
    {
        AiExecutionStatus.Timeout => "The AI model did not answer in time.",
        AiExecutionStatus.InvalidOutput => "The AI model's answer did not pass our safety and format checks, so it was discarded.",
        _ => "The AI service is busy or could not be reached.",
    };
}
