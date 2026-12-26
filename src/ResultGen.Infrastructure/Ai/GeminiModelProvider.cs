using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;
using ResultGen.Core.Ai;

namespace ResultGen.Infrastructure.Ai;

/// <summary>
/// Gemma on the Gemini API through Google's OpenAI-compatible endpoint (ADR-0008). Configuration section "AI":
/// Gemini:ApiKey (user-secrets only), Model, FallbackModel, Endpoint, TimeoutSeconds, FallbackTimeoutSeconds,
/// RequestsPerMinutePerSchool, JsonMode. Switching models is a configuration change only (ADR-0011).
/// Without a key, IsConfigured is false and the rest of the app works as usual.
/// </summary>
public sealed class GeminiModelProvider : IAiModelProvider, IDisposable
{
    public const string DefaultModel = "gemma-4-26b-a4b-it";
    public const string DefaultFallbackModel = "gemini-3-flash-preview";
    public const string DefaultEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/";

    public GeminiModelProvider(IConfiguration configuration)
    {
        var section = configuration.GetSection("AI");
        Settings = new AiSettings(
            Model: section["Model"] is { Length: > 0 } model ? model : DefaultModel,
            TimeoutSeconds: section.GetValue("TimeoutSeconds", 20),
            RequestsPerMinutePerSchool: section.GetValue("RequestsPerMinutePerSchool", 20),
            JsonMode: section.GetValue("JsonMode", false),
            // Missing key = the default backup; an empty string switches the fallback off.
            FallbackModel: section["FallbackModel"] is { } fallback ? fallback.Trim() : DefaultFallbackModel,
            FallbackTimeoutSeconds: section.GetValue("FallbackTimeoutSeconds", 25),
            JobTimeoutSeconds: section.GetValue("JobTimeoutSeconds", 30),
            JobFallbackTimeoutSeconds: section.GetValue("JobFallbackTimeoutSeconds", 60),
            // A photo of a sheet shows names, so it must hold fictional data until a school has approved this (ADR-0021).
            SheetReading: section.GetValue("SheetReading", configuration.GetValue("Seed:Enabled", false)));

        var apiKey = section["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey)) return;

        var endpoint = new Uri(section["Endpoint"] is { Length: > 0 } configured ? configured : DefaultEndpoint);
        var credential = new ApiKeyCredential(apiKey);

        // With a fallback, the primary gets no SDK retry: a busy model goes straight to the backup.
        // Without one, one retry on a temporary network or 429/5xx error. The agent runner adds the time limits.
        // The SDK's network timeout must allow the longest budget (background jobs); AgentRunner enforces the
        // per-call limit with a cancellation token.
        Client = Create(credential, endpoint, Settings.Model, Math.Max(Settings.TimeoutSeconds, Settings.JobFallbackTimeoutSeconds), retries: Settings.HasFallback ? 0 : 1);
        if (Settings.HasFallback)
        {
            FallbackClient = Create(credential, endpoint, Settings.FallbackModel!, Math.Max(Settings.FallbackTimeoutSeconds, Settings.JobFallbackTimeoutSeconds), retries: 0);
        }
    }

    private static IChatClient Create(ApiKeyCredential credential, Uri endpoint, string model, int timeoutSeconds, int retries) =>
        new PdfAsImageClient(new OpenAIClient(credential, new OpenAIClientOptions
        {
            Endpoint = endpoint,
            RetryPolicy = new ClientRetryPolicy(maxRetries: retries),
            NetworkTimeout = TimeSpan.FromSeconds(timeoutSeconds),
        }).GetChatClient(model).AsIChatClient());

    public bool IsConfigured => Client is not null;
    public AiSettings Settings { get; }
    public IChatClient? Client { get; }
    public IChatClient? FallbackClient { get; }

    public void Dispose()
    {
        Client?.Dispose();
        FallbackClient?.Dispose();
    }
}
