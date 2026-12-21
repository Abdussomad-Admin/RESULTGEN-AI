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
    public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];

    public bool IsConfigured => Configured;
    public AiSettings Settings => new("fake-gemma", TimeoutSeconds, RequestsPerMinutePerSchool: 1000);
    public IChatClient? Client => Configured ? this : null;

    public void Reset()
    {
        _replies.Clear();
        Calls.Clear();
        Configured = true;
        TimeoutSeconds = 30;
    }

    public FakeAiModelProvider Reply(string text, long input = 900, long output = 250)
    {
        _replies.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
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
