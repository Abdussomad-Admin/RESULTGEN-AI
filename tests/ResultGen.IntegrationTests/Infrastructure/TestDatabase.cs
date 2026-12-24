using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure;

namespace ResultGen.IntegrationTests.Infrastructure;

/// <summary>
/// Builds the test connection string from the API project's user-secrets (same UserSecretsId), with the
/// database name replaced by resultgen_test. The developer's password is never written anywhere.
/// </summary>
public static class TestDatabase
{
    public const string DatabaseName = "resultgen_test";

    public const string SkipReason =
        "PostgreSQL tests skipped: set ConnectionStrings:ResultGen with dotnet user-secrets " +
        "(see docs/09-guides/developer-setup.md). The tests use a separate database named resultgen_test.";

    private static readonly Lazy<string?> Value = new(() =>
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("RESULTGEN_TEST_CONNECTION");
        var configured = fromEnvironment ?? new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .Build()
            .GetConnectionString(DependencyInjection.ConnectionStringName);

        if (string.IsNullOrWhiteSpace(configured)) return null;

        return new NpgsqlConnectionStringBuilder(configured) { Database = DatabaseName }.ConnectionString;
    });

    public static string? ConnectionString => Value.Value;

    public static bool IsConfigured => ConnectionString is not null;

    /// <summary>Drops and migrates a test database. Call it before the test API starts: the API's AiJobWorker opens
    /// connections as soon as it runs, and dropping the database would kill them while the pool still offers them
    /// ("connection was forcibly closed"), failing every test at random.</summary>
    public static async Task RecreateAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ResultGenDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new ResultGenDbContext(options, new TenantContext());
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }
}

/// <summary>A [Fact] that is skipped, with a clear reason, when no PostgreSQL connection string is configured.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!TestDatabase.IsConfigured) Skip = TestDatabase.SkipReason;
    }
}
