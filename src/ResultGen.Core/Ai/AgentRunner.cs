using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.AI;

namespace ResultGen.Core.Ai;

/// <summary>Settings for model access. Read from configuration section "AI" by Infrastructure.</summary>
public sealed record AiSettings(string Model, int TimeoutSeconds = 30, int RequestsPerMinutePerSchool = 20, bool JsonMode = false);

/// <summary>Gives agents a chat client, or says that AI is not configured (no API key). Implemented in
/// Infrastructure; tests swap in a fake client.</summary>
public interface IAiModelProvider
{
    bool IsConfigured { get; }
    AiSettings Settings { get; }

    /// <summary>The client, or null when IsConfigured is false.</summary>
    IChatClient? Client { get; }
}

/// <summary>Versioned agent instructions, embedded from Ai/Prompts/*.md.</summary>
public static class PromptLibrary
{
    public const string TeacherInterventionV1 = "teacher-intervention.v1";

    public static string Load(string version)
    {
        using var stream = typeof(PromptLibrary).Assembly.GetManifestResourceStream($"Prompts.{version}.md")
            ?? throw new InvalidOperationException($"Prompt '{version}' is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

public sealed record AgentCallResult<T>(
    T? Value,
    AiExecutionStatus Status,
    string? Error,
    int Attempts,
    long? InputTokens,
    long? OutputTokens,
    int LatencyMs) where T : class;

/// <summary>
/// Calls a model once, validates the reply, and on invalid output sends the validation errors back for one
/// "repair" attempt. A time limit covers the whole call. Network retries happen inside the client (one retry,
/// configured in Infrastructure). Never throws for model problems: the result says what happened.
/// </summary>
public sealed class AgentRunner(IAiModelProvider provider)
{
    public const int MaxAttempts = 2;

    public async Task<AgentCallResult<T>> RunAsync<T>(
        string systemPrompt,
        string userPrompt,
        Func<string?, (T? Value, IReadOnlyList<string> Errors)> validate,
        CancellationToken ct) where T : class
    {
        var client = provider.Client ?? throw new InvalidOperationException("AI is not configured.");
        var settings = provider.Settings;
        var options = new ChatOptions
        {
            ModelId = settings.Model,
            Temperature = 0.2f,
            ResponseFormat = settings.JsonMode ? ChatResponseFormat.Json : null,
        };
        List<ChatMessage> messages = [new(ChatRole.System, systemPrompt), new(ChatRole.User, userPrompt)];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        var watch = Stopwatch.StartNew();
        long? inputTokens = null, outputTokens = null;
        var attempts = 0;
        IReadOnlyList<string> lastErrors = [];

        try
        {
            while (attempts < MaxAttempts)
            {
                attempts++;
                var response = await client.GetResponseAsync(messages, options, timeout.Token);
                inputTokens = Add(inputTokens, response.Usage?.InputTokenCount);
                outputTokens = Add(outputTokens, response.Usage?.OutputTokenCount);

                var (value, errors) = validate(response.Text);
                if (value is not null && errors.Count == 0)
                {
                    return new(value, AiExecutionStatus.Succeeded, null, attempts, inputTokens, outputTokens, Elapsed(watch));
                }

                lastErrors = errors;
                messages.Add(new ChatMessage(ChatRole.Assistant, response.Text ?? string.Empty));
                messages.Add(new ChatMessage(ChatRole.User,
                    "Your reply was rejected by the validator:\n- " + string.Join("\n- ", errors) +
                    "\nReply again with ONE corrected JSON object only, following every rule."));
            }

            return new(null, AiExecutionStatus.InvalidOutput, Truncate(string.Join(" | ", lastErrors)), attempts, inputTokens, outputTokens, Elapsed(watch));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(null, AiExecutionStatus.Timeout, $"No reply within {settings.TimeoutSeconds} seconds.", attempts, inputTokens, outputTokens, Elapsed(watch));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type and status only: provider messages can echo request details.
            return new(null, AiExecutionStatus.Error, Truncate(Describe(ex)), attempts, inputTokens, outputTokens, Elapsed(watch));
        }
    }

    private static string Describe(Exception ex)
    {
        var status = ex.GetType().GetProperty("Status", BindingFlags.Public | BindingFlags.Instance)?.GetValue(ex);
        return status is null ? ex.GetType().Name : $"{ex.GetType().Name} (HTTP {status})";
    }

    private static long? Add(long? total, long? value) => value is null ? total : (total ?? 0) + value;

    private static int Elapsed(Stopwatch watch) => (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds);

    private static string Truncate(string text) => text.Length <= 1000 ? text : text[..1000];
}

/// <summary>At most N AI requests per school per minute (in memory, per API instance). Protects cost and the
/// provider's quota.</summary>
public sealed class AiRateLimiter(TimeProvider clock)
{
    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _calls = [];
    private readonly Lock _lock = new();

    public bool TryAcquire(Guid schoolId, int perMinute)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (!_calls.TryGetValue(schoolId, out var queue)) _calls[schoolId] = queue = new Queue<DateTimeOffset>();
            while (queue.Count > 0 && now - queue.Peek() >= TimeSpan.FromMinutes(1)) queue.Dequeue();
            if (queue.Count >= perMinute) return false;
            queue.Enqueue(now);
            return true;
        }
    }
}
