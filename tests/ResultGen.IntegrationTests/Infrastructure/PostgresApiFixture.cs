using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.IntegrationTests.Infrastructure;

/// <summary>
/// One API instance and one freshly created resultgen_test database (drop, migrate, seed) shared by all
/// PostgreSQL tests in a run.
/// </summary>
public sealed class PostgresApiFixture : IAsyncLifetime
{
    public ApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (!TestDatabase.IsConfigured) return;

        Factory = new ApiFactory(TestDatabase.ConnectionString);
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync();
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null) await Factory.DisposeAsync();
    }

    /// <summary>A client signed in with a cookie as the given seeded user.</summary>
    public async Task<HttpClient> SignInAsync(string email, string password = ApiFactory.SeedPassword)
    {
        var client = Factory.CreateHttpsClient();
        var response = await TryLoginAsync(client, email, password);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Login as {email} failed: {(int)response.StatusCode}");
        return client;
    }

    public static Task<HttpResponseMessage> TryLoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password });
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresApiFixture>
{
    public const string Name = "PostgreSQL";
}
