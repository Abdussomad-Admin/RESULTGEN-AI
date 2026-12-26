using System.Collections.Concurrent;
using ResultGen.Core.Common;

namespace ResultGen.Core.Ai.Orchestration;

public enum StepStatus
{
    Waiting,
    Running,
    Succeeded,

    /// <summary>The computed figures are ready, but the AI wording is not (model busy or its reply was rejected).
    /// Later steps still run: they use the figures, never the wording.</summary>
    Partial,

    /// <summary>Not needed or not possible, with the reason (for example no student is below the threshold).</summary>
    Skipped,
    Failed,
}

/// <summary>What a step produced. Evidence is the typed C# record later steps may read; Output is the agent's
/// validated reply, for people only.</summary>
public sealed record StepOutcome(StepStatus Status, string? Message = null, object? Evidence = null, object? Output = null)
{
    /// <summary>The draft this step saved for review: "recommendation", "learning-path" or "parent-report".</summary>
    public string? ResultKind { get; init; }
    public Guid? ResultId { get; init; }

    public bool HasEvidence => Status is StepStatus.Succeeded or StepStatus.Partial;
}

/// <summary>Lets a step read the typed evidence of a step it needs.</summary>
public sealed class StepContext(IReadOnlyDictionary<string, StepOutcome> outcomes)
{
    public T Evidence<T>(string stepKey) where T : class =>
        outcomes.TryGetValue(stepKey, out var outcome) && outcome.Evidence is T evidence
            ? evidence
            : throw new InvalidOperationException($"Step '{stepKey}' has no {typeof(T).Name}.");
}

/// <param name="Needs">Steps whose evidence this one needs: it is skipped when one of them has none.</param>
/// <param name="After">Steps that must finish first, whatever their result.</param>
public sealed record WorkflowStep(
    string Key,
    IReadOnlyList<string> Needs,
    IReadOnlyList<string> After,
    TimeSpan Timeout,
    Func<StepContext, CancellationToken, Task<StepOutcome>> Run);

/// <summary>
/// Runs a workflow as a dependency graph (ADR-0015). Plain C#, no AI decides what runs. A step starts as soon as
/// the steps it depends on have finished, so independent steps run at the same time. Each step has its own time
/// limit, and one step failing never stops the others. Knows nothing about databases or models.
/// </summary>
public static class WorkflowEngine
{
    public static async Task<IReadOnlyDictionary<string, StepOutcome>> RunAsync(
        IReadOnlyList<WorkflowStep> steps,
        Func<WorkflowStep, Task> onStarted,
        Func<WorkflowStep, StepOutcome, Task> onFinished,
        Action<WorkflowStep, Exception> onUnexpected,
        CancellationToken ct)
    {
        var outcomes = new ConcurrentDictionary<string, StepOutcome>();
        var tasks = new Dictionary<string, Task>();
        foreach (var step in InOrder(steps))
        {
            tasks[step.Key] = RunStepAsync(step, step.Needs.Concat(step.After).Distinct().Select(k => tasks[k]).ToArray());
        }

        await Task.WhenAll(tasks.Values);
        return outcomes;

        async Task RunStepAsync(WorkflowStep step, Task[] before)
        {
            await Task.WhenAll(before);
            var missing = step.Needs.FirstOrDefault(k => !outcomes[k].HasEvidence);
            StepOutcome outcome;
            if (missing is not null)
            {
                outcome = new StepOutcome(StepStatus.Skipped, outcomes[missing].Status == StepStatus.Skipped
                    ? outcomes[missing].Message
                    : "Skipped because an earlier step it needs did not finish.");
            }
            else
            {
                await onStarted(step);
                outcome = await ExecuteAsync(step);
            }

            outcomes[step.Key] = outcome;
            await onFinished(step, outcome);
        }

        async Task<StepOutcome> ExecuteAsync(WorkflowStep step)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(step.Timeout);
            try
            {
                return await step.Run(new StepContext(outcomes), limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new StepOutcome(StepStatus.Failed, $"The step did not finish within {step.Timeout.TotalSeconds:0} seconds.");
            }
            catch (ConflictException ex)
            {
                // Services use 409 for "nothing to do here": not enough data, no gaps, results not published.
                return new StepOutcome(StepStatus.Skipped, ex.Message);
            }
            catch (Exception ex) when (ex is UpstreamFailedException or ServiceUnavailableException or ForbiddenException)
            {
                return new StepOutcome(StepStatus.Failed, ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                onUnexpected(step, ex);
                return new StepOutcome(StepStatus.Failed, "Something went wrong in this step.");
            }
        }
    }

    /// <summary>Dependencies first, otherwise in the order given. Rejects duplicate keys, unknown dependencies and loops.</summary>
    public static IReadOnlyList<WorkflowStep> InOrder(IReadOnlyList<WorkflowStep> steps)
    {
        var known = steps.Select(s => s.Key).ToHashSet();
        if (known.Count != steps.Count) throw new ArgumentException("Step keys must be unique.", nameof(steps));
        var unknown = steps.SelectMany(s => s.Needs.Concat(s.After)).FirstOrDefault(k => !known.Contains(k));
        if (unknown is not null) throw new ArgumentException($"Unknown dependency '{unknown}'.", nameof(steps));

        var ordered = new List<WorkflowStep>();
        var done = new HashSet<string>();
        while (ordered.Count < steps.Count)
        {
            var next = steps.FirstOrDefault(s => !done.Contains(s.Key) && s.Needs.Concat(s.After).All(done.Contains))
                ?? throw new ArgumentException("The steps depend on each other in a loop.", nameof(steps));
            ordered.Add(next);
            done.Add(next.Key);
        }

        return ordered;
    }
}
