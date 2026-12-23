using ResultGen.Core.Ai;

namespace ResultGen.Api.Infrastructure;

/// <summary>
/// Runs queued AI jobs one at a time (ADR-0013). Built-in ASP.NET Core BackgroundService: no Hangfire or message
/// broker. Wakes when a job is queued, and otherwise checks the database every few seconds (which also picks up
/// jobs left over from before a restart). Each job runs in its own DI scope, with the tenant set from the job.
/// </summary>
public sealed class AiJobWorker(IServiceScopeFactory scopes, AiJobSignal signal, ILogger<AiJobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            bool worked;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                worked = await scope.ServiceProvider.GetRequiredService<AiJobService>().RunNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // For example the database is not reachable yet. Log, wait, try again.
                logger.LogWarning(ex, "AI job worker could not check the queue");
                worked = false;
            }

            if (!worked)
            {
                try { await signal.WaitAsync(Poll, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
