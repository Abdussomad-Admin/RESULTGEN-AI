using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure;
using ResultGen.Infrastructure.Persistence;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>How the app behaves in the Docker image (ADR-0014). No database needed.</summary>
public sealed class HostingTests : IDisposable
{
    private readonly string _webRoot = Directory.CreateTempSubdirectory("resultgen-web-").FullName;

    public HostingTests()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), "<title>ResultGen test page</title>");
        File.WriteAllText(Path.Combine(_webRoot, "assets", "app-abc123.js"), "export {}");
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    private WebApplicationFactory<Program> WithWebApp(params (string Key, string Value)[] settings) =>
        new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseWebRoot(_webRoot);
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
        });

    private static HttpClient Https(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    [Theory]
    [InlineData("/")]
    [InlineData("/ai-reviews")]
    [InlineData("/insights/students/1/2")]
    public async Task Page_addresses_open_the_web_app(string path)
    {
        await using var factory = WithWebApp();
        var response = await Https(factory).GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ResultGen test page", await response.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", response.Headers.CacheControl!.ToString());
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self';", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
    }

    [Fact]
    public async Task Hashed_files_are_cached_and_unknown_api_addresses_stay_404()
    {
        await using var factory = WithWebApp();
        var client = Https(factory);

        var asset = await client.GetAsync("/assets/app-abc123.js");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Contains("immutable", asset.Headers.CacheControl!.ToString());

        var unknown = await client.GetAsync("/api/v1/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.DoesNotContain("ResultGen test page", await unknown.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/students")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_client_address_behind_the_proxy()
    {
        await using var factory = WithWebApp(
            ("ReverseProxy:Enabled", "true"), ("ReverseProxy:ClientIpHeader", "CF-Connecting-IP"));
        // ApiFactory's in-memory settings win over UseSetting, so the limit is lowered the same way it sets it.
        await using var limited = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
            Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(config,
                new Dictionary<string, string?> { ["RateLimiting:AuthPermitLimit"] = "2" })));
        var client = Https(limited);

        async Task<HttpStatusCode> Try(string clientIp)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register") { Content = JsonContent.Create(new { email = "a@example.test", password = "x" }) };
            request.Headers.Add("CF-Connecting-IP", clientIp);
            request.Headers.Add("X-Forwarded-For", Guid.NewGuid().ToString()); // a faked entry must not help
            return (await client.SendAsync(request)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotFound, await Try("203.0.113.1"));
        Assert.Equal(HttpStatusCode.NotFound, await Try("203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Try("203.0.113.1"));
        Assert.Equal(HttpStatusCode.NotFound, await Try("203.0.113.2"));
    }

    [Fact]
    public void Neon_url_becomes_an_encrypted_npgsql_connection()
    {
        var result = new NpgsqlConnectionStringBuilder(PostgresConnection.Normalize(
            "postgresql://demo_user:p%40ss%2Fword@ep-test-123.eu-central-1.aws.neon.tech/resultgen?sslmode=require&channel_binding=require"));

        Assert.Equal("ep-test-123.eu-central-1.aws.neon.tech", result.Host);
        Assert.Equal(5432, result.Port);
        Assert.Equal("resultgen", result.Database);
        Assert.Equal("demo_user", result.Username);
        Assert.Equal("p@ss/word", result.Password);
        Assert.Equal(SslMode.Require, result.SslMode);
    }

    [Theory]
    [InlineData("postgres://u:p@db.example.test/x?sslmode=disable", SslMode.Require)]
    [InlineData("postgres://u:p@db.example.test/x?sslmode=verify-full", SslMode.VerifyFull)]
    [InlineData("Host=db.example.test;Username=u;Password=p", SslMode.Require)]
    [InlineData("Host=localhost;Username=u;Password=p", SslMode.Prefer)]
    [InlineData("postgres://u:p@localhost:5433/x?sslmode=disable", SslMode.Disable)]
    public void Remote_databases_are_always_encrypted(string value, SslMode expected) =>
        Assert.Equal(expected, new NpgsqlConnectionStringBuilder(PostgresConnection.Normalize(value)).SslMode);

    [Fact]
    public void An_unreadable_url_does_not_leak_the_password()
    {
        var error = Assert.Throws<FormatException>(() => PostgresConnection.Normalize("postgres://u:secret-value@"));
        Assert.DoesNotContain("secret-value", error.ToString());
    }
}

/// <summary>Starts the app exactly like the public demo does: Production, empty database, migrate and seed.</summary>
public sealed class ProductionStartupTests
{
    [PostgresFact]
    public async Task Production_with_the_demo_flags_migrates_seeds_and_protects_the_shared_accounts()
    {
        var connection = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!) { Database = "resultgen_test_hosting" }.ConnectionString;
        var options = new DbContextOptionsBuilder<ResultGenDbContext>().UseNpgsql(connection).Options;
        await using var db = new ResultGenDbContext(options, new TenantContext());
        await db.Database.EnsureDeletedAsync();
        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:ResultGen", connection);
                builder.UseSetting("Database:MigrateOnStartup", "true");
                builder.UseSetting("Seed:Enabled", "true");
                builder.UseSetting("Seed:DemoPassword", ApiFactory.SeedPassword);
                builder.UseSetting("Demo:SharedAccounts", "true");
            });
            var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

            var login = await PostgresApiFixture.TryLoginAsync(client, "admin@greenfield.demo", ApiFactory.SeedPassword);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me")).StatusCode);

            var change = await client.PostAsJsonAsync("/api/auth/manage/info", new { oldPassword = ApiFactory.SeedPassword, newPassword = "Another-Passw0rd!" });
            Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
            var twoFactor = await client.PostAsJsonAsync("/api/auth/manage/2fa", new { enable = true });
            Assert.Equal(HttpStatusCode.Forbidden, twoFactor.StatusCode);

            var parents = await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonArray>("/api/v1/users?role=Parent");
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/users/{parents![0]!["id"]}/password-link", null)).StatusCode);

            // The API explorer and its description are for development only.
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);

            // The sign-in keys are in the database, so a restart does not sign everyone out.
            Assert.NotEmpty(await db.DataProtectionKeys.AsNoTracking().ToListAsync());
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public void Production_refuses_to_seed_without_a_demo_password()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:ResultGen", TestDatabase.ConnectionString);
            builder.UseSetting("Seed:Enabled", "true");
            builder.UseSetting("Seed:DemoPassword", "");
        });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Seed:DemoPassword", error.ToString());
    }
}
