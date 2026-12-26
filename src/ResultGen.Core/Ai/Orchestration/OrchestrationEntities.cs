using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Ai.Orchestration;

public enum WorkflowKind
{
    /// <summary>One class, subject and term: all the class agents.</summary>
    ClassTermReview,

    /// <summary>A learning path for one chosen student and subject.</summary>
    StudentLearningPath,

    /// <summary>A parent report for one student and term.</summary>
    ParentUpdate,

    /// <summary>Only the Assessment Intelligence agent: suggests topics for questions and sections that have none.</summary>
    TopicCheck,
}

public enum RunStatus
{
    Queued,
    Running,
    Succeeded,

    /// <summary>At least one step worked and at least one did not.</summary>
    PartlySucceeded,
    Failed,
}

/// <summary>One run of a named workflow (ADR-0015). Kept as the audit trail of which agents ran, on what
/// evidence, for how long and with which model.</summary>
public sealed class OrchestrationRun : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public WorkflowKind Workflow { get; set; }
    public RunStatus Status { get; set; }
    public Guid TermId { get; set; }
    public Guid SchoolClassId { get; set; }

    /// <summary>Empty for a parent update, which covers every subject.</summary>
    public Guid? SubjectId { get; set; }

    /// <summary>Set for the workflows about one student.</summary>
    public Guid? StudentId { get; set; }

    public Guid? RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    public List<OrchestrationStep> Steps { get; set; } = [];
}

public sealed class OrchestrationStep : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid RunId { get; set; }

    /// <summary>The agent's name, for example "learning-gap-detection". Unique in a run.</summary>
    public required string Key { get; set; }
    public int Order { get; set; }

    /// <summary>Comma-separated keys of the steps this one waited for.</summary>
    public string WaitsFor { get; set; } = "";
    public StepStatus Status { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Empty when code alone was enough and no model was called.</summary>
    public string? Model { get; set; }
    public string? FallbackFromModel { get; set; }
    public string? PromptVersion { get; set; }
    public int? Attempts { get; set; }
    public int? ModelLatencyMs { get; set; }
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }

    /// <summary>The computed figures (jsonb), with student codes and never names.</summary>
    public string? EvidenceJson { get; set; }

    /// <summary>The agent's validated reply (jsonb).</summary>
    public string? OutputJson { get; set; }
    public string? ResultKind { get; set; }
    public Guid? ResultId { get; set; }
}
