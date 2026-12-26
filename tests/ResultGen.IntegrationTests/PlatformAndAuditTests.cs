using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ResultGen.Core.Identity;
using ResultGen.Core.Platform;
using ResultGen.Infrastructure.Identity;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>A real school from nothing, the platform owner's limits, invite links and the activity log.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PlatformAndAuditTests(PostgresApiFixture fixture)
{
    private const string OwnerEmail = "owner@platform.test";
    private const string OwnerPassword = "Owner-Only-Passw0rd!";
    private const string Schools = "/api/v1/platform/schools";

    [PostgresFact]
    public async Task A_new_school_is_fully_usable_without_any_seed_data()
    {
        // Its own empty database: migrations only, the owner from configuration, no demo schools.
        await using var empty = new EmptyInstallation();
        await empty.PrepareAsync();
        var owner = await SignInAsync(empty, OwnerEmail, OwnerPassword);
        Assert.Empty((await owner.GetFromJsonAsync<JsonArray>(Schools))!);

        var invite = await JsonAsync(await owner.PostAsJsonAsync(Schools, new { name = "Hilltop College", adminFullName = "Ngozi Head", adminEmail = "head@hilltop.test" }));
        var token = (string)invite["token"]!;
        var visitor = empty.CreateHttpsClient();
        var info = await JsonAsync(await visitor.PostAsJsonAsync("/api/v1/invites/lookup", new { token }));
        Assert.Equal(("Hilltop College", true), ((string)info["schoolName"]!, (bool)info["isNewAccount"]!));

        var weak = await visitor.PostAsJsonAsync("/api/v1/invites/accept", new { token, password = "alllowercase" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode); // and the link still works afterwards
        Assert.Equal(HttpStatusCode.NoContent, (await visitor.PostAsJsonAsync("/api/v1/invites/accept", new { token, password = "Hilltop-Passw0rd!" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await visitor.PostAsJsonAsync("/api/v1/invites/accept", new { token, password = "Hilltop-Passw0rd!" })).StatusCode);

        var admin = await SignInAsync(empty, "head@hilltop.test", "Hilltop-Passw0rd!");
        var me = await JsonAsync(await admin.GetAsync("/api/v1/me"));
        Assert.Equal(("SchoolAdmin", "Hilltop College", false), ((string)me["role"]!, (string)me["school"]!["name"]!, (bool)me["isPlatformOwner"]!));

        // Every page of an empty school opens.
        foreach (var url in new[] { "dashboard/summary", "dashboard/learning", "sessions", "classes", "subjects", "students", "users", "teacher-assignments", "parent-links", "assessments", "interventions",
                     "ai/recommendations", "ai/parent-reports", "ai/learning-paths", "ai/orchestration/runs", "insights/settings", "audit-logs", "audit-logs/options" })
        {
            var page = await admin.GetAsync($"/api/v1/{url}");
            Assert.True(page.IsSuccessStatusCode, $"{url}: {(int)page.StatusCode} {await page.Content.ReadAsStringAsync()}");
        }

        async Task<Guid> PostAsync(string url, object body)
        {
            var created = await JsonAsync(await admin.PostAsJsonAsync($"/api/v1/{url}", body));
            return (Guid)(created["id"] ?? created["assessment"]!["id"])!;
        }

        var session = await PostAsync("sessions", new { name = "2026/2027", startDate = "2026-09-14", endDate = "2027-07-23" });
        await admin.PostAsync($"/api/v1/sessions/{session}/set-current", null);
        var sessions = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/sessions"))!;
        var term = (Guid?)sessions[0]!["terms"]!.AsArray().FirstOrDefault(t => (string?)t!["name"] == "First")?["id"]
            ?? await PostAsync("terms", new { academicSessionId = session, name = "First", startDate = "2026-09-14", endDate = "2026-12-18" });
        (await admin.PostAsync($"/api/v1/terms/{term}/set-current", null)).EnsureSuccessStatusCode();
        var schoolClass = await PostAsync("classes", new { name = "JSS 1A", level = "JSS 1" });
        var subject = await PostAsync("subjects", new { name = "Mathematics", code = "MTH" });
        var topic = await PostAsync($"subjects/{subject}/topics", new { name = "Algebra", order = 1 });
        var teacherId = await PostAsync("users", new { email = "teacher@hilltop.test", fullName = "Tola Teacher", role = "Teacher", password = "Teacher-Passw0rd!" });
        await PostAsync("teacher-assignments", new { teacherUserId = teacherId, schoolClassId = schoolClass, subjectId = subject, academicSessionId = session });
        var student = await PostAsync("students", new { admissionNumber = "H/1", firstName = "Ada", lastName = "Obi", gender = "Female", schoolClassId = schoolClass });

        // The teacher enters scores; the admin publishes a result with the default grades.
        var teacher = await SignInAsync(empty, "teacher@hilltop.test", "Teacher-Passw0rd!");
        foreach (var component in (await admin.GetFromJsonAsync<JsonArray>("/api/v1/assessment-components"))!)
        {
            var max = (decimal)component!["maxScore"]!;
            var created = await JsonAsync(await teacher.PostAsJsonAsync("/api/v1/assessments", new
            {
                termId = term, schoolClassId = schoolClass, subjectId = subject, kind = "TermComponent", componentId = (Guid)component["id"]!,
                title = "First term", maxScore = max, sections = new[] { new { topicId = topic, maxScore = max } },
            }));
            (await teacher.PutAsJsonAsync($"/api/v1/assessments/{created["assessment"]!["id"]}/scores",
                new { scores = new[] { new { studentId = student, sectionId = (Guid)created["sections"]![0]!["id"]!, score = max * 0.8m } } })).EnsureSuccessStatusCode();
        }

        (await admin.PostAsync($"/api/v1/results/{term}/{schoolClass}/publish", null)).EnsureSuccessStatusCode();
        var result = (await JsonAsync(await admin.GetAsync($"/api/v1/results/{term}/{schoolClass}")))["students"]![0]!["subjects"]![0]!;
        Assert.Equal((80m, "A"), ((decimal)result["total"]!, (string)result["grade"]!));

        // The owner sees counts only.
        var row = Assert.Single((await owner.GetFromJsonAsync<JsonArray>(Schools))!)!;
        Assert.Equal((1, 2, 1), ((int)row["students"]!, (int)row["staff"]!, (int)row["admins"]!));
        Assert.Null(row["openInviteUntil"]);
        foreach (var url in new[] { "students", "results", "dashboard/summary", "audit-logs", "users", $"results/{term}/{schoolClass}" })
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"/api/v1/{url}")).StatusCode);
    }

    [PostgresFact]
    public async Task Invite_links_expire_are_replaced_and_can_reset_only_this_schools_admin()
    {
        await CreateOwnerAsync();
        var owner = await fixture.SignInAsync(OwnerEmail, OwnerPassword);
        var visitor = fixture.Factory.CreateHttpsClient();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var email = $"head@{tag}.test";
        var first = await JsonAsync(await owner.PostAsJsonAsync(Schools, new { name = $"School {tag}", adminFullName = "Head", adminEmail = email }));
        var school = (Guid)first["schoolId"]!;
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Schools, new { name = $"school {tag}", adminFullName = "Head", adminEmail = "x@y.test" })).StatusCode);

        async Task<HttpStatusCode> AcceptAsync(string token, string password) => (await visitor.PostAsJsonAsync("/api/v1/invites/accept", new { token, password })).StatusCode;
        async Task<string> InviteAsync() => (string)(await JsonAsync(await owner.PostAsJsonAsync($"{Schools}/{school}/invites", new { fullName = "Head", email })))["token"]!;

        // A second link replaces the first; an expired one is refused. The secret itself is not in the database.
        var second = await InviteAsync();
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync((string)first["token"]!, "First-Passw0rd!"));
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
            var open = await db.SchoolInvites.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.SchoolId == school && i.RevokedAt == null);
            Assert.NotEqual(second, open.TokenHash);
            await db.SchoolInvites.IgnoreQueryFilters().Where(i => i.Id == open.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync(second, "First-Passw0rd!"));

        // Two people opening one link at the same moment: exactly one account.
        var third = await InviteAsync();
        var race = await Task.WhenAll(AcceptAsync(third, "First-Passw0rd!"), AcceptAsync(third, "First-Passw0rd!"));
        Assert.Single(race, HttpStatusCode.NoContent);
        await fixture.SignInAsync(email, "First-Passw0rd!");

        // The same admin forgot the password: a new link sets a new one, and the old one stops working.
        Assert.Equal(HttpStatusCode.NoContent, await AcceptAsync(await InviteAsync(), "Second-Passw0rd!"));
        await fixture.SignInAsync(email, "Second-Passw0rd!");
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), email, "First-Passw0rd!")).StatusCode);

        // A link can never take over an account of another school, or of someone who is not an admin.
        foreach (var other in new[] { DevelopmentSeeder.Greenfield.AdminEmail, DevelopmentSeeder.Greenfield.TeacherEmail(1), OwnerEmail })
            Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"{Schools}/{school}/invites", new { fullName = "Head", email = other })).StatusCode);
    }

    [PostgresFact]
    public async Task Only_the_configured_owner_reaches_the_platform_pages()
    {
        foreach (var email in new[] { DevelopmentSeeder.Greenfield.AdminEmail, DevelopmentSeeder.Greenfield.TeacherEmail(1), DevelopmentSeeder.Greenfield.ParentEmail(1), DevelopmentSeeder.Greenfield.StudentEmail(1) })
        {
            var client = await fixture.SignInAsync(email);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Schools)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Schools, new { name = "Mine", adminFullName = "Me", adminEmail = "me@me.test" })).StatusCode);
        }

        // The demo data makes no owner, the shared demo password is refused, and an existing person is never promoted.
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.Null(await users.FindByEmailAsync("platform@resultgen.demo"));
        await SetupAsync(users, "demo-owner@platform.test", ApiFactory.SeedPassword);
        Assert.Null(await users.FindByEmailAsync("demo-owner@platform.test"));
        await SetupAsync(users, "weak-owner@platform.test", "weak");
        Assert.Null(await users.FindByEmailAsync("weak-owner@platform.test"));
        await SetupAsync(users, DevelopmentSeeder.Greenfield.TeacherEmail(1), OwnerPassword);
        Assert.False((await users.FindByEmailAsync(DevelopmentSeeder.Greenfield.TeacherEmail(1)))!.IsPlatformAdmin);
    }

    [PostgresFact]
    public async Task An_owner_account_that_is_not_configured_is_locked_and_the_configured_one_works()
    {
        const string legacy = "legacy-owner@platform.test";
        const string next = "next-owner@platform.test";
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), "platform@resultgen.demo", ApiFactory.SeedPassword)).StatusCode);

        // As the old seed left it: an owner with the shared demo password, and a session that is still open.
        Assert.True((await users.CreateAsync(new AppUser { UserName = legacy, Email = legacy, FullName = "Old", IsPlatformAdmin = true }, ApiFactory.SeedPassword)).Succeeded);
        var session = await fixture.SignInAsync(legacy, ApiFactory.SeedPassword);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync(Schools)).StatusCode);

        await RestartAsync(next, OwnerPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.GetAsync(Schools)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), legacy, ApiFactory.SeedPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await fixture.SignInAsync(next, OwnerPassword)).GetAsync(Schools)).StatusCode);

        // A new configured password replaces the old one; without any configured owner, the account is locked too.
        await RestartAsync(next, "Changed-" + OwnerPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), next, OwnerPassword)).StatusCode);
        await fixture.SignInAsync(next, "Changed-" + OwnerPassword);
        await RestartAsync("", "");
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), next, "Changed-" + OwnerPassword)).StatusCode);
    }

    [PostgresFact]
    public async Task Updating_an_older_database_locks_the_owner_account_the_demo_seed_used_to_create()
    {
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!) { Database = "resultgen_test_upgrade" }.ConnectionString;
        await using var db = new ResultGenDbContext(new DbContextOptionsBuilder<ResultGenDbContext>().UseNpgsql(connection).Options, new ResultGen.Core.Tenancy.TenantContext());
        await db.Database.EnsureDeletedAsync();
        try
        {
            await db.GetService<IMigrator>().MigrateAsync("QuestionAssessments"); // the version before this change
            db.Users.AddRange(
                new AppUser { UserName = "old", Email = "platform@resultgen.demo", FullName = "Old owner", IsPlatformAdmin = true, SecurityStamp = "before" },
                new AppUser { UserName = "teacher", Email = "teacher@school.test", FullName = "Teacher", SecurityStamp = "before" });
            await db.SaveChangesAsync();
            await db.Database.MigrateAsync();

            var after = await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
            Assert.False(after[0].IsPlatformAdmin);
            Assert.True(after[0].LockoutEnabled && after[0].LockoutEnd > DateTimeOffset.UtcNow.AddYears(100));
            Assert.NotEqual("before", after[0].SecurityStamp);
            Assert.Equal((null, "before"), (after[1].LockoutEnd, after[1].SecurityStamp)); // nobody else is touched
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task The_log_names_changed_fields_but_never_their_values_and_can_be_filtered()
    {
        var admin = await fixture.SignInAsync(DevelopmentSeeder.Riverside.AdminEmail);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var created = await JsonAsync(await admin.PostAsJsonAsync("/api/v1/students", new { admissionNumber = $"AUD/{tag}", firstName = "Secretname", lastName = "Obi", gender = "Female" }));
        var id = (Guid)created["id"]!;
        (await admin.PutAsJsonAsync($"/api/v1/students/{id}", new { admissionNumber = $"AUD/{tag}", firstName = "Othername", lastName = "Obi", gender = "Female" })).EnsureSuccessStatusCode();

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        async Task<JsonArray> LogAsync(string query) => (await JsonAsync(await admin.GetAsync($"/api/v1/audit-logs?pageSize=100&{query}")))["items"]!.AsArray();
        var entries = (await LogAsync($"entityType=Student&from={today}&to={today}")).Where(e => (Guid?)e!["entityId"] == id).ToList();
        Assert.Equal(["student.updated", "student.created"], entries.Select(e => (string)e!["action"]!)); // one entry each, not two
        Assert.Equal("FirstName", (string?)entries[0]!["changedFields"]);
        Assert.Equal("Riverside Academy Admin", (string?)entries[0]!["userName"]);

        // An approved score change: the log counts it and leaves the score out.
        var assessment = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/assessments"))!.First(a => (string?)a!["status"] == "Open")!["id"];
        var grid = await JsonAsync(await admin.GetAsync($"/api/v1/assessments/{assessment}/scores"));
        var row = grid["students"]!.AsArray().First(s => s!["scores"]![0] is not null)!;
        var before = (decimal)row["scores"]![0]!;
        async Task SaveAsync(decimal score) => (await admin.PutAsJsonAsync($"/api/v1/assessments/{assessment}/scores",
            new { scores = new[] { new { studentId = (Guid)row["studentId"]!, sectionId = (Guid)grid["assessment"]!["sections"]![0]!["id"]!, score } } })).EnsureSuccessStatusCode();
        await SaveAsync(before == 1.37m ? 1.38m : 1.37m);
        var scores = await LogAsync("entityType=Assessment");
        Assert.Equal("scores.saved", (string?)scores[0]!["action"]);
        await SaveAsync(before);

        var everything = await admin.GetStringAsync("/api/v1/audit-logs?pageSize=100");
        foreach (var hidden in new[] { "Secretname", "Othername", $"AUD/{tag}", "1.37" }) Assert.DoesNotContain(hidden, everything);
        Assert.Empty(await LogAsync("to=2020-01-01"));
        Assert.Empty(await LogAsync($"userId={Guid.NewGuid()}"));
        var options = await JsonAsync(await admin.GetAsync("/api/v1/audit-logs/options"));
        Assert.Contains("Student", options["entityTypes"]!.AsArray().Select(t => (string?)t));
        var teacher = await fixture.SignInAsync(DevelopmentSeeder.Riverside.TeacherEmail(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher.GetAsync("/api/v1/audit-logs")).StatusCode);
    }

    [PostgresFact]
    public async Task A_change_the_service_did_not_log_is_still_recorded_and_large_changes_become_one_entry()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var school = await db.Schools.SingleAsync(s => s.Slug == DevelopmentSeeder.Riverside.Slug);
        var userId = Guid.NewGuid();
        scope.ServiceProvider.GetRequiredService<ResultGen.Core.Tenancy.TenantContext>().Set(school.Id, userId, SchoolRole.SchoolAdmin);
        await using var transaction = await db.Database.BeginTransactionAsync(); // rolled back at the end

        var student = await db.Students.OrderBy(s => s.AdmissionNumber).FirstAsync();
        student.LastName += "x";
        await db.SaveChangesAsync();
        foreach (var score in await db.SectionScores.Take(30).ToListAsync()) score.Score = 0.01m;
        foreach (var s in await db.Students.ToListAsync()) s.DateOfBirth = new DateOnly(2012, 1, 1);
        await db.SaveChangesAsync();

        var entries = await db.AuditLogs.AsNoTracking().Where(l => l.UserId == userId).OrderBy(l => l.Id).ToListAsync();
        Assert.Equal(3, entries.Count);
        Assert.Equal(("student.changed", student.Id, "LastName"), (entries[0].Action, entries[0].EntityId!.Value, entries[0].ChangedFields));
        var scores = Assert.Single(entries, e => e.Action == "sectionscore.changed");
        Assert.Equal((null, "Score"), (scores.EntityId, scores.ChangedFields));
        Assert.Contains("30", scores.Details);
        Assert.Null(Assert.Single(entries, e => e.EntityType == "Student" && e.ChangedFields == "DateOfBirth").EntityId);
        await transaction.RollbackAsync();
    }

    // ---- helpers ----

    /// <summary>An installation as a real customer gets it: only migrations and the owner from configuration.</summary>
    private sealed class EmptyInstallation() : ApiFactory(ConnectionString)
    {
        private static string ConnectionString =>
            new Npgsql.NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!) { Database = "resultgen_test_empty" }.ConnectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting(PlatformOwnerSetup.EmailKey, OwnerEmail);
            builder.UseSetting(PlatformOwnerSetup.PasswordKey, OwnerPassword);
        }

        public Task PrepareAsync() => TestDatabase.RecreateAsync(ConnectionString);

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            var options = new DbContextOptionsBuilder<ResultGenDbContext>().UseNpgsql(ConnectionString).Options;
            await using var db = new ResultGenDbContext(options, new ResultGen.Core.Tenancy.TenantContext());
            await db.Database.EnsureDeletedAsync();
        }
    }

    private async Task CreateOwnerAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await SetupAsync(scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), OwnerEmail, OwnerPassword);
    }

    /// <summary>What a start of the app does: a fresh scope, so nothing is remembered from before.</summary>
    private async Task RestartAsync(string email, string password)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await SetupAsync(scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), email, password);
    }

    private static Task SetupAsync(UserManager<AppUser> users, string email, string password) => new PlatformOwnerSetup(users,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PlatformOwnerSetup.EmailKey] = email, [PlatformOwnerSetup.PasswordKey] = password, [DevelopmentSeeder.PasswordConfigKey] = ApiFactory.SeedPassword,
        }).Build(), NullLogger<PlatformOwnerSetup>.Instance).RunAsync();

    private static async Task<HttpClient> SignInAsync(ApiFactory factory, string email, string password)
    {
        var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await PostgresApiFixture.TryLoginAsync(client, email, password)).StatusCode);
        return client;
    }

    private static async Task<JsonNode> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }
}
