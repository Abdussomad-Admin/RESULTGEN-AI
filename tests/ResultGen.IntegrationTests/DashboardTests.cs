using System.Net;
using System.Net.Http.Json;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class DashboardTests(PostgresApiFixture fixture)
{
    private sealed record Counts(int Students, int Classes, int Subjects, int? Teachers, int? Parents, int? TeacherAssignments);
    private sealed record ClassCount(Guid SchoolClassId, string ClassName, int Students);
    private sealed record Recent(Guid Id, string AdmissionNumber);
    private sealed record Setup(bool HasCurrentSession, int TermsInCurrentSession, int StudentsEnrolledPercent, int AssignmentCoveragePercent);
    private sealed record Period(Guid Id, string Name);
    private sealed record Summary(Period? CurrentSession, Period? CurrentTerm, Counts Counts, List<ClassCount> StudentsPerClass, List<Recent> RecentStudents, Setup? Setup);

    [PostgresFact]
    public async Task Admin_summary_counts_only_own_school()
    {
        var admin = await fixture.SignInAsync(DevelopmentSeeder.Greenfield.AdminEmail);

        var summary = await admin.GetFromJsonAsync<Summary>("/api/v1/dashboard/summary");

        Assert.NotNull(summary);
        Assert.Equal("2026/2027", summary.CurrentSession?.Name);
        Assert.Equal("First term", summary.CurrentTerm?.Name);
        Assert.Equal(40, summary.Counts.Students);
        Assert.Equal(2, summary.Counts.Classes);
        Assert.Equal(5, summary.Counts.Subjects);
        Assert.True(summary.Counts.Teachers >= 2); // other tests may add teachers to Greenfield
        Assert.Equal(new[] { 20, 20 }, summary.StudentsPerClass.Select(c => c.Students));
        Assert.All(summary.RecentStudents, s => Assert.StartsWith("GFC/", s.AdmissionNumber));
        Assert.NotNull(summary.Setup);
        Assert.Equal(3, summary.Setup.TermsInCurrentSession);
        Assert.Equal(100, summary.Setup.StudentsEnrolledPercent);
        // Seed: 7 of the 10 class-subject pairs have a teacher (teacher 2 covers JSS 2A only).
        Assert.Equal(70, summary.Setup.AssignmentCoveragePercent);
    }

    [PostgresFact]
    public async Task Teacher_summary_is_scoped_to_assigned_classes()
    {
        var teacher = await fixture.SignInAsync(DevelopmentSeeder.Greenfield.TeacherEmail(2));

        var summary = await teacher.GetFromJsonAsync<Summary>("/api/v1/dashboard/summary");

        Assert.Equal(20, summary!.Counts.Students);
        Assert.Null(summary.Counts.Teachers);
        Assert.Equal(3, summary.Counts.TeacherAssignments);
        Assert.Equal("JSS 2A", Assert.Single(summary.StudentsPerClass).ClassName);
        Assert.Null(summary.Setup);
    }

    [PostgresFact]
    public async Task Parent_summary_counts_only_linked_children()
    {
        var parent = await fixture.SignInAsync(DevelopmentSeeder.Riverside.ParentEmail(1));

        var summary = await parent.GetFromJsonAsync<Summary>("/api/v1/dashboard/summary");

        Assert.Equal(2, summary!.Counts.Students);
        Assert.Null(summary.Counts.TeacherAssignments);
        Assert.All(summary.RecentStudents, s => Assert.StartsWith("RSA/", s.AdmissionNumber));
    }

    [PostgresFact]
    public async Task Anonymous_summary_returns_401()
    {
        var client = fixture.Factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/v1/dashboard/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
