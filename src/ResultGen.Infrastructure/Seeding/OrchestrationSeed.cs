using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ResultGen.Core;
using ResultGen.Core.Ai;
using ResultGen.Core.Ai.Orchestration;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// Demo data for Greenfield: a finished class review (JSS 2A Mathematics) and an approved learning path for one
/// fictional student. Runs the real orchestrator, calculators, validators and database code; only the model is replaced
/// by <see cref="DemoModelProvider"/>, so the demo works when the free AI is busy. The pages show "demo-sample" as the
/// model. Idempotent: skipped when the school already has a run.
/// </summary>
internal static class OrchestrationSeed
{
    /// <summary>First child of the first demo parent: has one gap, in Algebra.</summary>
    private const string PathStudent = "GFC/2026/001";

    internal static async Task SeedAsync(ResultGenDbContext db, Guid schoolId, Guid teacherId, IConfiguration configuration, ILogger logger, CancellationToken ct)
    {
        if (await db.OrchestrationRuns.AnyAsync(ct)) return;
        var term = await db.Terms.Where(t => t.IsCurrent && t.AcademicSession!.IsCurrent).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        var schoolClass = await db.SchoolClasses.Where(c => c.Name == "JSS 2A").Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        var subject = await db.Subjects.Where(s => s.Code == "MTH").Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        var student = await db.Students.Where(s => s.AdmissionNumber == PathStudent).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (term is null || schoolClass is null || subject is null || student is null) return;

        // A separate container, so the scripted model can never answer a real request.
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddLogging();
        services.AddResultGenCore();
        services.AddResultGenInfrastructure();
        services.Replace(ServiceDescriptor.Singleton<IAiModelProvider, DemoModelProvider>());
        await using var provider = services.BuildServiceProvider();

        try
        {
            var path = await RunAsync(new StartRunRequest(WorkflowKind.StudentLearningPath, term.Value, null, subject, student));
            await using (var scope = Scope())
            {
                await scope.ServiceProvider.GetRequiredService<LearningPathService>().ApproveAsync(path.Steps.Single().ResultId!.Value,
                    new ReviewRequest("Fictional demo data: checked against the class scheme of work."), ct);
            }

            await RunAsync(new StartRunRequest(WorkflowKind.ClassTermReview, term.Value, schoolClass, subject, null));
            logger.LogInformation("Seed: fictional AI class review and learning path added.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // For example a school whose demo scores were edited so that no gap is left. The app works without it.
            logger.LogWarning(ex, "Seed: the demo AI workflow was not added.");
        }

        AsyncServiceScope Scope()
        {
            var scope = provider.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Set(schoolId, teacherId, SchoolRole.Teacher);
            return scope;
        }

        async Task<OrchestrationRunDto> RunAsync(StartRunRequest request)
        {
            await using var scope = Scope();
            return await scope.ServiceProvider.GetRequiredService<OrchestrationService>().RunNowAsync(request, ct);
        }
    }
}
