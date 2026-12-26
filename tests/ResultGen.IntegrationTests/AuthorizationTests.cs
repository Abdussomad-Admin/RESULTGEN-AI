using System.Net;
using System.Net.Http.Json;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AuthorizationTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;

    [PostgresFact]
    public async Task Parent_cannot_create_a_student()
    {
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));

        var response = await parent.PostAsJsonAsync("/api/v1/students", new
        {
            admissionNumber = "GFC/2026/999",
            firstName = "New",
            lastName = "Student",
            gender = "Female",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Parent_sees_only_linked_children()
    {
        var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));

        var page = await parent.GetFromJsonAsync<PagedBody<StudentBody>>("/api/v1/students");

        Assert.Equal(2, page!.TotalCount);
    }

    [PostgresFact]
    public async Task Teacher_sees_only_students_in_assigned_classes()
    {
        // Seed: teacher 2 teaches only in JSS 2A (20 students).
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(2));

        var page = await teacher.GetFromJsonAsync<PagedBody<StudentBody>>("/api/v1/students?pageSize=100");

        Assert.Equal(20, page!.TotalCount);
        Assert.All(page.Items, s => Assert.Equal("JSS 2A", s.CurrentClass?.Name));
    }

    [PostgresFact]
    public async Task Teacher_cannot_manage_school_setup()
    {
        var teacher = await fixture.SignInAsync(Greenfield.TeacherEmail(1));

        var response = await teacher.PostAsJsonAsync("/api/v1/classes", new { name = "JSS 3A", level = "JSS 3" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Me_returns_school_role_and_permissions_from_the_cookie()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var me = await admin.GetFromJsonAsync<MeBody>("/api/v1/me");

        Assert.Equal("Greenfield College", me!.School?.Name);
        Assert.Equal("SchoolAdmin", me.Role);
        Assert.Equal("School", me.Permissions["students.manage"]);
    }

    [PostgresFact]
    public async Task Account_locks_after_five_failed_logins()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var email = $"lockout-{Guid.NewGuid():N}@greenfield.demo";
        const string password = "Correct-Passw0rd!";
        var created = await admin.PostAsJsonAsync("/api/v1/users",
            new { email, fullName = "Lockout Test", role = "Teacher", password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var client = fixture.Factory.CreateHttpsClient();
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failed = await PostgresApiFixture.TryLoginAsync(client, email, "Wrong-Passw0rd!");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        // Even the correct password is refused while the account is locked.
        var locked = await PostgresApiFixture.TryLoginAsync(client, email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Contains("LockedOut", await locked.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Validation_errors_return_problem_details()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var response = await admin.PostAsJsonAsync("/api/v1/subjects", new { name = "", code = "x" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"code\"", body);
        Assert.Contains("\"name\"", body);
    }

    [PostgresFact]
    public async Task Creating_a_user_writes_an_audit_entry()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var email = $"audit-{Guid.NewGuid():N}@greenfield.demo";
        var created = await admin.PostAsJsonAsync("/api/v1/users",
            new { email, fullName = "Audit Test", role = "Parent", password = "Correct-Passw0rd!" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var audit = await admin.GetStringAsync("/api/v1/audit-logs?pageSize=100");

        Assert.Contains("user.created", audit);
        Assert.DoesNotContain(email, audit); // the log points to the account, it does not copy personal data
        Assert.DoesNotContain("Correct-Passw0rd!", audit);
    }
}
