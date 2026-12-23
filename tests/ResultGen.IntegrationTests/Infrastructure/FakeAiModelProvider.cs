using Microsoft.Extensions.AI;
using ResultGen.Core.Ai;

namespace ResultGen.IntegrationTests.Infrastructure;

/// <summary>
/// Replaces the Gemini provider in the test API: no network, scripted replies, and a record of every prompt
/// so tests can check that no real names were sent. Shared by all tests in the PostgreSQL collection, which
/// run one after another.
/// </summary>
public sealed class FakeAiModelProvider : IAiModelProvider, IChatClient
{
    private readonly Queue<Func<CancellationToken, Task<ChatResponse>>> _replies = new();

    public bool Configured { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>A scripted backup model (off by default). Set with UseFallback().</summary>
    public FakeAiModelProvider? Fallback { get; private set; }

    public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];

    public bool IsConfigured => Configured;
    public AiSettings Settings => new("fake-gemma", TimeoutSeconds, RequestsPerMinutePerSchool: 1000,
        FallbackModel: Fallback is null ? null : "fake-flash", FallbackTimeoutSeconds: TimeoutSeconds,
        JobTimeoutSeconds: TimeoutSeconds, JobFallbackTimeoutSeconds: TimeoutSeconds);
    public IChatClient? Client => Configured ? this : null;
    public IChatClient? FallbackClient => Configured ? Fallback : null;

    public FakeAiModelProvider UseFallback()
    {
        Fallback = new FakeAiModelProvider();
        return Fallback;
    }

    /// <summary>Like Google's "model is experiencing high demand".</summary>
    public FakeAiModelProvider Busy(int status = 503)
    {
        _replies.Enqueue(_ => Task.FromException<ChatResponse>(new FakeProviderException(status)));
        return this;
    }

    public void Reset()
    {
        _replies.Clear();
        Calls.Clear();
        Configured = true;
        TimeoutSeconds = 30;
        Fallback = null;
    }

    public FakeAiModelProvider Reply(string text, long input = 900, long output = 250)
    {
        _replies.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        }));
        return this;
    }

    /// <summary>A reply built from the request (for agents whose valid output depends on the evidence sent).</summary>
    public FakeAiModelProvider ReplyFrom(Func<IReadOnlyList<ChatMessage>, string> build, long input = 600, long output = 200)
    {
        _replies.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, build(Calls[^1])))
        {
            Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        }));
        return this;
    }

    public FakeAiModelProvider Hang()
    {
        _replies.Enqueue(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });
        return this;
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
    {
        Calls.Add(messages.ToList());
        return _replies.Count == 0
            ? throw new InvalidOperationException("The fake AI has no scripted reply left.")
            : _replies.Dequeue()(ct);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

/// <summary>Has an int Status, like System.ClientModel's ClientResultException.</summary>
public sealed class FakeProviderException(int status) : Exception("This model is currently experiencing high demand.")
{
    public int Status => status;
}
