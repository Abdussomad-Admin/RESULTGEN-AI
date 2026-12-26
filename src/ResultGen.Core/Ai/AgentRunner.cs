using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.AI;

namespace ResultGen.Core.Ai;

/// <summary>Settings for model access. Read from configuration section "AI" by Infrastructure.
/// FallbackModel (empty = none) answers once when the primary model is busy (HTTP 5xx or 429) or too slow
/// (ADR-0011). Worst case is TimeoutSeconds + FallbackTimeoutSeconds.</summary>
public sealed record AiSettings(
    string Model,
    int TimeoutSeconds = 20,
    int RequestsPerMinutePerSchool = 20,
    bool JsonMode = false,
    string? FallbackModel = null,
    int FallbackTimeoutSeconds = 25,
    int JobTimeoutSeconds = 30,
    int JobFallbackTimeoutSeconds = 60,
    bool SheetReading = true)
{
    public bool HasFallback => !string.IsNullOrWhiteSpace(FallbackModel);

    /// <summary>Time limits for a call made while a person waits on the page.</summary>
    public AiBudget Interactive => new(TimeoutSeconds, FallbackTimeoutSeconds);

    /// <summary>Longer limits for a call made by the background AI job worker (ADR-0013).</summary>
    public AiBudget Background => new(JobTimeoutSeconds, JobFallbackTimeoutSeconds);
}

/// <summary>Seconds allowed for the primary model and for the fallback model.</summary>
public sealed record AiBudget(int PrimarySeconds, int FallbackSeconds);

/// <summary>Gives agents a chat client, or says that AI is not configured (no API key). Implemented in
/// Infrastructure; tests swap in a fake client.</summary>
public interface IAiModelProvider
{
    bool IsConfigured { get; }
    AiSettings Settings { get; }

    /// <summary>The client for Settings.Model, or null when IsConfigured is false.</summary>
    IChatClient? Client { get; }

    /// <summary>The client for Settings.FallbackModel, or null when there is no fallback.</summary>
    IChatClient? FallbackClient { get; }
}

/// <summary>Versioned agent instructions, embedded from Ai/Prompts/*.md.</summary>
public static class PromptLibrary
{
    public const string TeacherInterventionV1 = "teacher-intervention.v1";
    public const string ParentInsightV1 = "parent-insight.v1";
    public const string PerformanceAnalysisV1 = "performance-analysis.v1";
    public const string LearningGapDetectionV1 = "learning-gap-detection.v1";
    public const string ProgressMonitoringV1 = "progress-monitoring.v1";
    public const string AssessmentIntelligenceV1 = "assessment-intelligence.v1";
    public const string AssessmentIntelligenceV2 = "assessment-intelligence.v2";
    public const string LearningPathV1 = "learning-path.v1";

    public const string SheetReaderV1 = "sheet-reader.v1";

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
    int LatencyMs,
    string Model,
    string? FallbackFromModel = null) where T : class
{
    public bool FallbackUsed => FallbackFromModel is not null;

    /// <summary>The provider's HTTP status when Status is Error, if it had one.</summary>
    public int? HttpStatus { get; init; }
}

/// <summary>
/// Calls a model, validates the reply, and on invalid output sends the validation errors back for one "repair"
/// attempt. Each model has its own time limit. If the primary model is busy (HTTP 5xx or 429) or times out and a
/// fallback model is configured, the same request is sent once to the fallback (ADR-0011). Invalid output is not
/// a reason to fall back: the model answered. Never throws for model problems: the result says what happened.
/// </summary>
public sealed class AgentRunner(IAiModelProvider provider)
{
    public const int MaxAttempts = 2;

    public async Task<AgentCallResult<T>> RunAsync<T>(
        string systemPrompt,
        string userPrompt,
        Func<string?, (T? Value, IReadOnlyList<string> Errors)> validate,
        CancellationToken ct,
        AiBudget? budget = null) where T : class
    {
        var client = provider.Client ?? throw new InvalidOperationException("AI is not configured.");
        var settings = provider.Settings;
        budget ??= settings.Interactive;
        var watch = Stopwatch.StartNew();

        var primary = await RunOneAsync(client, settings.Model, budget.PrimarySeconds, settings.JsonMode,
            systemPrompt, new(ChatRole.User, userPrompt), validate, watch, ct);
        if (!ShouldFallBack(primary)) return primary;

        if (!settings.HasFallback || provider.FallbackClient is not { } fallbackClient)
        {
            return primary with { Error = Truncate($"{primary.Error} No fallback model is configured (AI:FallbackModel).") };
        }

        var fallback = await RunOneAsync(fallbackClient, settings.FallbackModel!, budget.FallbackSeconds, settings.JsonMode,
            systemPrompt, new(ChatRole.User, userPrompt), validate, watch, ct);
        return fallback with
        {
            FallbackFromModel = settings.Model,
            Attempts = primary.Attempts + fallback.Attempts,
            InputTokens = Add(primary.InputTokens, fallback.InputTokens),
            OutputTokens = Add(primary.OutputTokens, fallback.OutputTokens),
            Error = fallback.Error is null ? null : Truncate($"{settings.Model}: {primary.Error} Fallback {settings.FallbackModel}: {fallback.Error}"),
        };
    }

    /// <summary>The same with a photo or PDF. The backup model (Gemini Flash) reads pictures best, so it goes first here and the
    /// usual model is the backup.</summary>
    public async Task<AgentCallResult<T>> RunWithPictureAsync<T>(
        string systemPrompt, string userPrompt, DataContent picture, Func<string?, (T? Value, IReadOnlyList<string> Errors)> validate, CancellationToken ct, AiBudget budget) where T : class
    {
        var client = provider.Client ?? throw new InvalidOperationException("AI is not configured.");
        var settings = provider.Settings;
        var watch = Stopwatch.StartNew();
        var message = new ChatMessage(ChatRole.User, [new TextContent(userPrompt), picture]);
        if (!settings.HasFallback || provider.FallbackClient is not { } reader)
            return await RunOneAsync(client, settings.Model, budget.FallbackSeconds, settings.JsonMode, systemPrompt, message, validate, watch, ct);

        var first = await RunOneAsync(reader, settings.FallbackModel!, budget.FallbackSeconds, settings.JsonMode, systemPrompt, message, validate, watch, ct);
        if (!ShouldFallBack(first)) return first;
        var second = await RunOneAsync(client, settings.Model, budget.FallbackSeconds, settings.JsonMode, systemPrompt, message, validate, watch, ct);
        return second with
        {
            FallbackFromModel = settings.FallbackModel, Attempts = first.Attempts + second.Attempts,
            Error = second.Error is null ? null : Truncate($"{settings.FallbackModel}: {first.Error} {settings.Model}: {second.Error}"),
        };
    }

    /// <summary>Busy or slow: worth asking another model. Not for invalid output or client errors such as 400/401.</summary>
    private static bool ShouldFallBack<T>(AgentCallResult<T> result) where T : class =>
        result.Status == AiExecutionStatus.Timeout ||
        (result.Status == AiExecutionStatus.Error && result.HttpStatus is >= 500 or 429);

    private static async Task<AgentCallResult<T>> RunOneAsync<T>(
        IChatClient client, string model, int timeoutSeconds, bool jsonMode,
        string systemPrompt, ChatMessage userMessage,
        Func<string?, (T? Value, IReadOnlyList<string> Errors)> validate,
        Stopwatch watch, CancellationToken ct) where T : class
    {
        var options = new ChatOptions
        {
            ModelId = model,
            Temperature = 0.2f,
            ResponseFormat = jsonMode ? ChatResponseFormat.Json : null,
        };
        List<ChatMessage> messages = [new(ChatRole.System, systemPrompt), userMessage];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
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
                    return new(value, AiExecutionStatus.Succeeded, null, attempts, inputTokens, outputTokens, Elapsed(watch), model);
                }

                lastErrors = errors;
                messages.Add(new ChatMessage(ChatRole.Assistant, response.Text ?? string.Empty));
                messages.Add(new ChatMessage(ChatRole.User,
                    "Your reply was rejected by the validator:\n- " + string.Join("\n- ", errors) +
                    "\nReply again with ONE corrected JSON object only, following every rule."));
            }

            return new(null, AiExecutionStatus.InvalidOutput, Truncate(string.Join(" | ", lastErrors)), attempts, inputTokens, outputTokens, Elapsed(watch), model);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(null, AiExecutionStatus.Timeout, $"No reply within {timeoutSeconds} seconds.", attempts, inputTokens, outputTokens, Elapsed(watch), model);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type and status only: provider messages can echo request details.
            var status = HttpStatusOf(ex);
            var error = status is null ? ex.GetType().Name : $"{ex.GetType().Name} (HTTP {status})";
            return new(null, AiExecutionStatus.Error, Truncate(error), attempts, inputTokens, outputTokens, Elapsed(watch), model) { HttpStatus = status };
        }
    }

    /// <summary>The HTTP status of a provider exception (System.ClientModel's ClientResultException has an int
    /// Status), read by name so Core needs no provider package.</summary>
    private static int? HttpStatusOf(Exception ex) =>
        ex.GetType().GetProperty("Status", BindingFlags.Public | BindingFlags.Instance)?.GetValue(ex) is int status and > 0
            ? status
            : null;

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

    /// <param name="calls">How many model calls the request may make (a class review makes several).</param>
    public bool TryAcquire(Guid schoolId, int perMinute, int calls = 1)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (!_calls.TryGetValue(schoolId, out var queue)) _calls[schoolId] = queue = new Queue<DateTimeOffset>();
            while (queue.Count > 0 && now - queue.Peek() >= TimeSpan.FromMinutes(1)) queue.Dequeue();
            if (queue.Count + calls > perMinute) return false;
            for (var i = 0; i < calls; i++) queue.Enqueue(now);
            return true;
        }
    }
}
