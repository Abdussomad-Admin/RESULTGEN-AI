# Learning note 10: IChatClient and structured output

## IChatClient in one minute
`Microsoft.Extensions.AI` defines a tiny interface:

```csharp
public interface IChatClient : IDisposable
{
    Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default);
    IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(...);
    object? GetService(Type serviceType, object? serviceKey = null);
}
```

A `ChatMessage` has a role (System, User, Assistant) and text. `ChatResponse.Text` is the reply and
`ChatResponse.Usage` has `InputTokenCount` and `OutputTokenCount`. Providers ship adapters; ResultGen uses the OpenAI
adapter pointed at Google's OpenAI-compatible Gemini endpoint (ADR-0008):

```csharp
var client = new OpenAIClient(new ApiKeyCredential(apiKey), new OpenAIClientOptions { Endpoint = new Uri(endpoint) })
    .GetChatClient("gemma-4-26b-a4b-it")
    .AsIChatClient();
```

It is the same idea as `ILogger` or `IDbContext`: code depends on the interface, configuration picks the
implementation, and tests plug in a fake (`FakeAiModelProvider` replays scripted replies and records the prompts).

## Structured output: three levels
1. **Ask nicely:** "reply with JSON in this shape". Works most of the time.
2. **JSON mode** (`response_format: json_object`): the provider guarantees valid JSON, not your fields.
3. **JSON schema mode:** the provider constrains output to your schema. Not every model or endpoint supports it.

ResultGen does not depend on level 2 or 3, because support for Gemma on this endpoint can vary. Instead:
- the prompt shows the exact JSON shape (level 1);
- `InterventionPlanValidator` checks every rule: types, lengths, enums, topics and pseudonyms from the input,
  cited evidence, banned labelling phrases;
- if the reply fails, `AgentRunner` sends the list of errors back once ("Your reply was rejected by the validator: …
  reply again with one corrected JSON object") — the **repair retry**;
- if it fails again, the call is logged as `InvalidOutput` and nothing is saved.

Our own validator is the real safety net either way: a schema can force `"grouping": "small-group"`, but only code
that knows the input can check that `"S-104"` really is one of the students in the evidence.
