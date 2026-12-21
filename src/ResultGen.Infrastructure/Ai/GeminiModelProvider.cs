using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;
using ResultGen.Core.Ai;

namespace ResultGen.Infrastructure.Ai;

/// <summary>
/// Gemma on the Gemini API through Google's OpenAI-compatible endpoint (ADR-0008). Configuration section "AI":
/// Gemini:ApiKey (user-secrets only), Model, Endpoint, TimeoutSeconds, RequestsPerMinutePerSchool, JsonMode.
/// Without a key, IsConfigured is false and the rest of the app works as usual.
/// </summary>
public sealed class GeminiModelProvider : IAiModelProvider, IDisposable
{
    public const string DefaultModel = "gemma-4-26b-a4b-it";
    public const string DefaultEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/";

    public GeminiModelProvider(IConfiguration configuration)
    {
        var section = configuration.GetSection("AI");
        Settings = new AiSettings(
            Model: section["Model"] is { Length: > 0 } model ? model : DefaultModel,
            TimeoutSeconds: section.GetValue("TimeoutSeconds", 30),
            RequestsPerMinutePerSchool: section.GetValue("RequestsPerMinutePerSchool", 20),
            JsonMode: section.GetValue("JsonMode", false));

        var apiKey = section["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey)) return;

        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(section["Endpoint"] is { Length: > 0 } endpoint ? endpoint : DefaultEndpoint),
            // One retry on a temporary network or 429/5xx error; the agent runner adds the overall time limit.
            RetryPolicy = new ClientRetryPolicy(maxRetries: 1),
            NetworkTimeout = TimeSpan.FromSeconds(Settings.TimeoutSeconds),
        };
        Client = new OpenAIClient(new ApiKeyCredential(apiKey), options).GetChatClient(Settings.Model).AsIChatClient();
    }

    public bool IsConfigured => Client is not null;
    public AiSettings Settings { get; }
    public IChatClient? Client { get; }

    public void Dispose() => Client?.Dispose();
}
