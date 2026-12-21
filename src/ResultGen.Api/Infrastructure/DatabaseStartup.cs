using Microsoft.EntityFrameworkCore;
using ResultGen.Infrastructure;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Api.Infrastructure;

public static class DatabaseStartup
{
    /// <summary>Development only: apply pending migrations and seed demo data, if a database is configured.</summary>
    public static async Task PrepareDevelopmentDatabaseAsync(this WebApplication app)
    {
        if (!app.Configuration.HasDatabaseConnectionString())
        {
            app.Logger.LogWarning(
                "ConnectionStrings:ResultGen is not set; skipping migrations and seed. See docs/09-guides/developer-setup.md.");
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync();
    }
}
