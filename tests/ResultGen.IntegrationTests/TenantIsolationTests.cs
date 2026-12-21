using System.Net;
using System.Net.Http.Json;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>NFR-2: a user of one school can never read, change or link another school's records.</summary>
[Collection(PostgresCollection.Name)]
public sealed class TenantIsolationTests(PostgresApiFixture fixture)
{
    private static readonly DevelopmentSeeder.SchoolSeed Greenfield = DevelopmentSeeder.Greenfield;
    private static readonly DevelopmentSeeder.SchoolSeed Riverside = DevelopmentSeeder.Riverside;

    [PostgresFact]
    public async Task Admin_sees_only_own_schools_students()
    {
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var page = await greenfieldAdmin.GetFromJsonAsync<PagedBody<StudentBody>>("/api/v1/students?pageSize=100");

        Assert.NotNull(page);
        Assert.Equal(40, page.TotalCount);
        Assert.All(page.Items, s => Assert.StartsWith("GFC/", s.AdmissionNumber));
    }

    [PostgresFact]
    public async Task Reading_another_schools_student_returns_404_and_the_record_still_exists()
    {
        var riversideStudent = await FirstStudentOfAsync(Riverside);
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var response = await greenfieldAdmin.GetAsync($"/api/v1/students/{riversideStudent.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertRiversideStudentUnchangedAsync(riversideStudent);
    }

    [PostgresFact]
    public async Task Updating_another_schools_student_returns_404_and_changes_nothing()
    {
        var riversideStudent = await FirstStudentOfAsync(Riverside);
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);

        var response = await greenfieldAdmin.PutAsJsonAsync($"/api/v1/students/{riversideStudent.Id}", new
        {
            admissionNumber = "HACKED/1",
            firstName = "Changed",
            lastName = "ByOtherSchool",
            gender = "Male",
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertRiversideStudentUnchangedAsync(riversideStudent);
    }

    [PostgresFact]
    public async Task Linking_own_parent_to_another_schools_student_returns_404()
    {
        var riversideStudent = await FirstStudentOfAsync(Riverside);
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var parents = await greenfieldAdmin.GetFromJsonAsync<List<UserBody>>("/api/v1/users?role=Parent");
        var greenfieldParent = Assert.Single(parents!, p => p.Email == Greenfield.ParentEmail(1));

        var response = await greenfieldAdmin.PostAsJsonAsync("/api/v1/parent-links",
            new { parentUserId = greenfieldParent.Id, studentId = riversideStudent.Id });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertRiversideStudentUnchangedAsync(riversideStudent);
    }

    [PostgresFact]
    public async Task Enrolling_another_schools_student_returns_404()
    {
        var riversideStudent = await FirstStudentOfAsync(Riverside);
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var classes = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/classes");
        var sessions = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/sessions");

        var response = await greenfieldAdmin.PostAsJsonAsync("/api/v1/enrollments", new
        {
            studentId = riversideStudent.Id,
            schoolClassId = classes![0].Id,
            academicSessionId = sessions![0].Id,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertRiversideStudentUnchangedAsync(riversideStudent);
    }

    [PostgresFact]
    public async Task Assigning_another_schools_teacher_returns_404()
    {
        var riversideAdmin = await fixture.SignInAsync(Riverside.AdminEmail);
        var riversideTeachers = await riversideAdmin.GetFromJsonAsync<List<UserBody>>("/api/v1/users?role=Teacher");
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var classes = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/classes");
        var subjects = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/subjects");
        var sessions = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/sessions");

        var response = await greenfieldAdmin.PostAsJsonAsync("/api/v1/teacher-assignments", new
        {
            teacherUserId = riversideTeachers![0].Id,
            schoolClassId = classes![0].Id,
            subjectId = subjects![0].Id,
            academicSessionId = sessions![0].Id,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task Reference_data_is_per_school()
    {
        var greenfieldAdmin = await fixture.SignInAsync(Greenfield.AdminEmail);
        var riversideAdmin = await fixture.SignInAsync(Riverside.AdminEmail);

        var greenfieldClasses = await greenfieldAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/classes");
        var riversideClasses = await riversideAdmin.GetFromJsonAsync<List<NamedBody>>("/api/v1/classes");

        Assert.Equal(2, greenfieldClasses!.Count);
        Assert.Equal(2, riversideClasses!.Count);
        Assert.Empty(greenfieldClasses.Select(c => c.Id).Intersect(riversideClasses.Select(c => c.Id)));
    }

    private async Task<StudentBody> FirstStudentOfAsync(DevelopmentSeeder.SchoolSeed school)
    {
        var admin = await fixture.SignInAsync(school.AdminEmail);
        var page = await admin.GetFromJsonAsync<PagedBody<StudentBody>>("/api/v1/students?pageSize=1");
        return page!.Items.Single();
    }

    private async Task AssertRiversideStudentUnchangedAsync(StudentBody before)
    {
        var riversideAdmin = await fixture.SignInAsync(Riverside.AdminEmail);
        var after = await riversideAdmin.GetFromJsonAsync<StudentBody>($"/api/v1/students/{before.Id}");
        Assert.NotNull(after);
        Assert.Equal(before.AdmissionNumber, after.AdmissionNumber);
        Assert.Equal(before.FirstName, after.FirstName);
        Assert.Equal(before.LastName, after.LastName);
    }
}
