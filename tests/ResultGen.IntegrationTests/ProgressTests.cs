using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.IntegrationTests.Infrastructure;
using static ResultGen.Infrastructure.Seeding.DevelopmentSeeder;

namespace ResultGen.IntegrationTests;

/// <summary>One student's marks over terms and sessions: who may see which part.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ProgressTests(PostgresApiFixture fixture)
{
    [PostgresFact]
    public async Task Progress_runs_over_sessions_and_each_role_sees_only_its_part()
    {
        var admin = await fixture.SignInAsync(Greenfield.AdminEmail);
        Guid child, oldClass;
        AcademicSession earlier;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
            var school = await db.Schools.Where(s => s.Slug == Greenfield.Slug).Select(s => s.Id).SingleAsync();
            scope.ServiceProvider.GetRequiredService<TenantContext>().Set(school, null, null);
            child = await db.Students.Where(s => s.AdmissionNumber == "GFC/2026/001").Select(s => s.Id).SingleAsync(); // parent1's child in JSS 2A
            var maths = await db.Subjects.Where(s => s.Code == "MTH").Select(s => s.Id).SingleAsync();
            var topic = await db.Topics.Where(t => t.SubjectId == maths && t.Name == "Geometry").Select(t => t.Id).SingleAsync();

            // Last year in another class: two weak Geometry tests.
            var schoolClass = new SchoolClass { Name = $"JSS 1 {Guid.NewGuid():N}"[..12], Level = "JSS 1" };
            earlier = new AcademicSession { Name = "2025/2026", StartDate = new(2025, 9, 15), EndDate = new(2026, 7, 24) };
            var term = new Term { AcademicSessionId = earlier.Id, Name = TermName.First, StartDate = new(2025, 9, 15), EndDate = new(2025, 12, 19) };
            db.AddRange(schoolClass, earlier, term, new Enrollment { StudentId = child, SchoolClassId = schoolClass.Id, AcademicSessionId = earlier.Id });
            foreach (var month in new[] { 10, 11 })
            {
                var test = new Assessment { TermId = term.Id, SchoolClassId = schoolClass.Id, SubjectId = maths, Kind = AssessmentKind.Diagnostic, Title = $"Old test {month}", MaxScore = 10, Date = new(2025, month, 1) };
                var section = new AssessmentSection { AssessmentId = test.Id, TopicId = topic, MaxScore = 10, Order = 1 };
                db.AddRange(test, section, new SectionScore { SectionId = section.Id, StudentId = child, Score = 2 });
            }

            await db.SaveChangesAsync();
            oldClass = schoolClass.Id;
        }

        try
        {
            var url = $"/api/v1/students/{child}/progress";
            var maths = Maths((await admin.GetFromJsonAsync<JsonNode>(url))!);
            Assert.Equal(2, maths["terms"]!.AsArray().Count);
            Assert.StartsWith("2025/2026", (string)maths["terms"]![0]!["termLabel"]!); // oldest first
            Assert.Equal([20m, 20m], maths["terms"]![0]!["points"]!.AsArray().Select(p => (decimal)p!["percent"]!));

            // The teacher teaches Mathematics to JSS 2A this year only, and not English at all.
            var taught = (await (await fixture.SignInAsync(Greenfield.TeacherEmail(1))).GetFromJsonAsync<JsonNode>(url))!;
            Assert.Single(Maths(taught)["terms"]!.AsArray());
            Assert.DoesNotContain(taught["subjects"]!.AsArray(), s => (string?)s!["subjectName"] == "English Language");

            // Nothing is published: the parent and the student get an empty view, not the marks.
            var parent = await fixture.SignInAsync(Greenfield.ParentEmail(1));
            var student = await fixture.SignInAsync(Greenfield.StudentEmail(1));
            Assert.Empty((await parent.GetFromJsonAsync<JsonNode>(url))!["subjects"]!.AsArray());
            Assert.Empty((await student.GetFromJsonAsync<JsonNode>("/api/v1/my-learning/progress"))!["subjects"]!.AsArray());

            // Not their child, another school, and a student on the staff address.
            Assert.Equal(HttpStatusCode.NotFound, (await (await fixture.SignInAsync(Greenfield.ParentEmail(2))).GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await (await fixture.SignInAsync(Riverside.AdminEmail)).GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);
        }
        finally
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
            await db.SectionScores.IgnoreQueryFilters().Where(s => s.Section!.Assessment!.SchoolClassId == oldClass).ExecuteDeleteAsync();
            await db.Assessments.IgnoreQueryFilters().Where(a => a.SchoolClassId == oldClass).ExecuteDeleteAsync();
            await db.Enrollments.IgnoreQueryFilters().Where(e => e.SchoolClassId == oldClass).ExecuteDeleteAsync();
            await db.Terms.IgnoreQueryFilters().Where(t => t.AcademicSessionId == earlier.Id).ExecuteDeleteAsync();
            await db.AcademicSessions.IgnoreQueryFilters().Where(s => s.Id == earlier.Id).ExecuteDeleteAsync();
            await db.SchoolClasses.IgnoreQueryFilters().Where(c => c.Id == oldClass).ExecuteDeleteAsync();
        }
    }

    private static JsonNode Maths(JsonNode progress) => progress["subjects"]!.AsArray().Single(s => (string?)s!["subjectName"] == "Mathematics")!;
}
