using Microsoft.EntityFrameworkCore;
using ResultGen.Infrastructure;
using ResultGen.Infrastructure.Identity;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Api.Infrastructure;

public static class DatabaseStartup
{
    public const string MigrateKey = "Database:MigrateOnStartup";
    public const string SeedKey = "Seed:Enabled";

    /// <summary>
    /// Applies pending migrations (Database:MigrateOnStartup) and adds the fictional demo schools (Seed:Enabled).
    /// Creates the platform owner when PlatformOwner:Email and PlatformOwner:Password are set, and locks any other owner account.
    /// Migrations and seed are on by default in Development only. A real installation must never switch the seed on.
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        var development = app.Environment.IsDevelopment();
        var migrate = app.Configuration.GetValue(MigrateKey, development);
        var seed = app.Configuration.GetValue(SeedKey, development);
        var owner = !string.IsNullOrWhiteSpace(app.Configuration[PlatformOwnerSetup.EmailKey]);
        if (!migrate && !seed && !owner) return;

        if (!app.Configuration.HasDatabaseConnectionString())
        {
            if (!development) throw new InvalidOperationException("ConnectionStrings:ResultGen is not set.");
            app.Logger.LogWarning(
                "ConnectionStrings:ResultGen is not set; skipping migrations and seed. See docs/09-guides/developer-setup.md.");
            return;
        }

        if (seed && !development && string.IsNullOrWhiteSpace(app.Configuration[DevelopmentSeeder.PasswordConfigKey]))
        {
            throw new InvalidOperationException("Seed:Enabled is on, but Seed:DemoPassword is not set.");
        }

        await using var scope = app.Services.CreateAsyncScope();
        if (migrate) await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().Database.MigrateAsync();
        if (seed) await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync();
        await scope.ServiceProvider.GetRequiredService<PlatformOwnerSetup>().RunAsync();
    }
}
