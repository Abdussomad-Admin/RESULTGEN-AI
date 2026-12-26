using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Infrastructure.Persistence;
using ResultGen.IntegrationTests.Infrastructure;
using static ResultGen.Infrastructure.Seeding.DevelopmentSeeder;

namespace ResultGen.IntegrationTests;

/// <summary>Forgotten passwords without email: a school admin's one-time link (ADR-0020).</summary>
[Collection(PostgresCollection.Name)]
public sealed class PasswordLinkTests(PostgresApiFixture fixture)
{
    [PostgresFact]
    public async Task A_link_sets_a_new_password_once_and_ends_older_sessions()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var (id, email) = await NewTeacherAsync(admin);
        var user = await StampAsync(id);

        var first = await LinkAsync(admin, id);
        var second = await LinkAsync(admin, id);
        var token = (string)second["token"]!;
        Assert.InRange((DateTimeOffset)second["expiresAt"]!, DateTimeOffset.UtcNow.AddHours(23.9), DateTimeOffset.UtcNow.AddHours(24.1));
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync((string)first["token"]!, New)); // replaced by the second

        var visitor = fixture.Factory.CreateHttpsClient();
        var info = (await (await visitor.PostAsJsonAsync("/api/v1/invites/lookup", new { token })).Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal((email, false), ((string)info["email"]!, (bool)info["isNewAccount"]!));
        Assert.Equal(HttpStatusCode.BadRequest, await AcceptAsync(token, "weak"));
        Assert.Equal(HttpStatusCode.NoContent, await AcceptAsync(token, New));
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync(token, New));

        await fixture.SignInAsync(email, New);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostgresApiFixture.TryLoginAsync(fixture.Factory.CreateHttpsClient(), email, Old)).StatusCode);
        Assert.NotEqual(user, await StampAsync(id)); // sessions opened with the old password end at their next check
        var log = await admin.GetStringAsync("/api/v1/audit-logs?pageSize=100");
        Assert.Contains("password-link.created", log);
        Assert.Contains("password.reset", log);
        Assert.DoesNotContain(token, log);
    }

    [PostgresFact]
    public async Task An_expired_link_or_one_for_a_removed_or_promoted_account_is_refused()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var (id, email) = await NewTeacherAsync(admin);
        var expired = (string)(await LinkAsync(admin, id))["token"]!;
        await DbAsync(db => db.SchoolInvites.IgnoreQueryFilters().Where(i => i.UserId == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync(expired, New));

        var promoted = (string)(await LinkAsync(admin, id))["token"]!;
        await DbAsync(db => db.SchoolMemberships.IgnoreQueryFilters().Where(m => m.UserId == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, Core.Identity.SchoolRole.SchoolAdmin)));
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync(promoted, New));
        await fixture.SignInAsync(email, Old);

        await DbAsync(db => db.SchoolMemberships.IgnoreQueryFilters().Where(m => m.UserId == id).ExecuteDeleteAsync());
        Assert.Equal(HttpStatusCode.Conflict, await AcceptAsync(promoted, New));
    }

    [PostgresFact]
    public async Task Only_an_admin_of_the_same_school_can_make_a_link_and_never_for_an_admin()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var people = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/users"))!;
        Guid IdOf(string mail) => (Guid)people.Single(p => (string?)p!["email"] == mail)!["id"]!;
        var teacher = IdOf(Greenfield.TeacherEmail(1));
        var student = (await admin.GetFromJsonAsync<JsonObject>("/api/v1/students?pageSize=100"))!["items"]!.AsArray().First(s => (bool)s!["hasLogin"]!)!;

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/v1/users/{IdOf(Greenfield.AdminEmail)}/password-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsync($"/api/v1/students/{student["id"]}/login/password-link", null)).StatusCode);

        var other = await fixture.SignInAsync(Riverside.AdminEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/v1/users/{teacher}/password-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/v1/students/{student["id"]}/login/password-link", null)).StatusCode);
        foreach (var email in new[] { Greenfield.TeacherEmail(1), Greenfield.ParentEmail(1), Greenfield.StudentEmail(1) })
        {
            var client = await fixture.SignInAsync(email);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/users/{teacher}/password-link", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/students/{student["id"]}/login/password-link", null)).StatusCode);
        }
    }

    private const string Old = "Old-Passw0rd!x", New = "New-Passw0rd!x";

    private static async Task<(Guid Id, string Email)> NewTeacherAsync(HttpClient admin)
    {
        var email = $"t{Guid.NewGuid():N}@greenfield.demo";
        var response = await admin.PostAsJsonAsync("/api/v1/users", new { email, fullName = "Reset Test", role = "Teacher", password = Old });
        response.EnsureSuccessStatusCode();
        return ((Guid)(await response.Content.ReadFromJsonAsync<JsonObject>())!["id"]!, email);
    }

    private static async Task<JsonObject> LinkAsync(HttpClient admin, Guid id)
    {
        var response = await admin.PostAsync($"/api/v1/users/{id}/password-link", null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private async Task<HttpStatusCode> AcceptAsync(string token, string password) =>
        (await fixture.Factory.CreateHttpsClient().PostAsJsonAsync("/api/v1/invites/accept", new { token, password })).StatusCode;

    private Task<string?> StampAsync(Guid id) => DbAsync(db => db.Users.Where(u => u.Id == id).Select(u => u.SecurityStamp).SingleAsync());

    private async Task<T> DbAsync<T>(Func<ResultGenDbContext, Task<T>> query)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ResultGenDbContext>());
    }
}
