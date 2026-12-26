using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;

namespace ResultGen.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the real API in memory in the "Testing" environment: no user-secrets, no automatic migrations or
/// seeding of the development database. Clients use https so the Secure auth cookie is sent back.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string? _connectionString;

    /// <summary>No database: for tests that only need the HTTP pipeline (health, 401, disabled sign-up).</summary>
    public ApiFactory() : this(null)
    {
    }

    internal ApiFactory(string? connectionString) => _connectionString = connectionString;

    public const string SeedPassword = "Test-Only-Passw0rd!";

    /// <summary>The AI the test API talks to: scripted, offline.</summary>
    public FakeAiModelProvider FakeAi { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ResultGen"] = _connectionString,
            ["Seed:DemoPassword"] = SeedPassword,
            ["Seed:PublishResults"] = "false", // tests publish and unpublish JSS 2A themselves
            ["RateLimiting:AuthPermitLimit"] = "10000",
            ["RateLimiting:AiPermitLimit"] = "10000",
        }));
        builder.ConfigureTestServices(services => services.AddSingleton<IAiModelProvider>(FakeAi));
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false,
    });
}
