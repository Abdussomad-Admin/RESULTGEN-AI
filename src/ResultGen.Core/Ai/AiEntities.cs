using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai;

public enum AiExecutionStatus
{
    Succeeded,

    /// <summary>The model replied, but the reply failed validation even after the repair retry.</summary>
    InvalidOutput,

    /// <summary>No reply within the time limit (30 seconds by default).</summary>
    Timeout,

    /// <summary>Network, authentication or provider error.</summary>
    Error,
}

/// <summary>One call of an AI agent, successful or not (NFR-6). Never stores the prompt or the student
/// names; token counts and latency are for cost and performance monitoring.</summary>
public sealed class AIExecution : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Agent { get; set; }
    public required string PromptVersion { get; set; }
    /// <summary>The model that gave the final answer (or failed last).</summary>
    public required string Model { get; set; }

    /// <summary>The primary model, when it was busy or too slow and the fallback model answered (ADR-0011).</summary>
    public string? FallbackFromModel { get; set; }

    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public int LatencyMs { get; set; }
    public int Attempts { get; set; }
    public AiExecutionStatus Status { get; set; }

    /// <summary>Short reason when the call failed (validation errors or the error type). Never the API key.</summary>
    public string? Error { get; set; }

    public Guid? RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? RecommendationId { get; set; }

    /// <summary>The parent report this call produced (Parent Insight agent), if it succeeded.</summary>
    public Guid? ParentReportId { get; set; }
}

public enum RecommendationStatus
{
    /// <summary>Waiting for a teacher or admin. Nothing reaches students or parents in this state.</summary>
    Pending,
    Approved,

    /// <summary>Approved after the reviewer changed the plan; both versions are kept.</summary>
    Edited,
    Rejected,
}

/// <summary>AI output is only ever a suggestion until a person reviews it (FR-6.4, ADR-0009).</summary>
public sealed class AIRecommendation : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public required string Agent { get; set; }
    public required string PromptVersion { get; set; }
    /// <summary>The model that wrote the plan.</summary>
    public required string Model { get; set; }

    /// <summary>The primary model, when it was unavailable and the fallback model wrote the plan.</summary>
    public string? FallbackFromModel { get; set; }

    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }
    public Guid SubjectId { get; set; }
    public RecommendationStatus Status { get; set; }

    /// <summary>The validated plan exactly as the model produced it (jsonb).</summary>
    public required string OutputJson { get; set; }

    /// <summary>The reviewer's version, when they edited it (jsonb).</summary>
    public string? EditedJson { get; set; }

    /// <summary>The pseudonymised evidence the model was given (jsonb), kept so a reviewer can check every claim.</summary>
    public required string EvidenceJson { get; set; }

    public Guid? RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}

/// <summary>A Parent Insight report for one child and term (FR-6.2). Saved Pending; parents see it only after a
/// teacher or admin approves it (ADR-0009). Evidence never contains the child's name.</summary>
public sealed class ParentReport : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid TermId { get; set; }
    public Guid StudentId { get; set; }

    /// <summary>The class the child was in that term (for teacher scope).</summary>
    public Guid SchoolClassId { get; set; }

    public required string PromptVersion { get; set; }
    public required string Model { get; set; }
    public string? FallbackFromModel { get; set; }
    public RecommendationStatus Status { get; set; }
    public required string OutputJson { get; set; }
    public string? EditedJson { get; set; }
    public required string EvidenceJson { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}
