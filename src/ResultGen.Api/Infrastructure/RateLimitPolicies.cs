namespace ResultGen.Api.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>AI requests per signed-in person per minute (RateLimiting:AiPermitLimit), on top of the
    /// per-school limit in <see cref="ResultGen.Core.Ai.AiRateLimiter"/>.</summary>
    public const string Ai = "ai";
}
