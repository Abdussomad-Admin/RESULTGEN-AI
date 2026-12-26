using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Ai;
using ResultGen.Core.Identity;
using ResultGen.Core.Notifications;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;

namespace ResultGen.IntegrationTests;

/// <summary>
/// Day 6 security sweep: reads every endpoint the running API actually maps (so a new endpoint cannot be
/// forgotten), calls each one as a Riverside admin with Greenfield ids in the route and in the body, and expects
/// 400, 403 or 404, never data (2xx) and never a 409 that would reveal the record exists. Endpoints whose body
/// carries no other school's ids are listed in <see cref="OwnSchoolOnly"/>; any new endpoint that fits neither
/// rule makes the test fail until someone decides which list it belongs to.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TenantSweepTests(PostgresApiFixture fixture)
{
    /// <summary>Endpoints with no route ids and no other-school ids in the body: they act on the caller's own
    /// school only (tenant filters), so a Greenfield id cannot reach them.</summary>
    private static readonly HashSet<string> OwnSchoolOnly =
    [
        "GET api/v1/sessions", "POST api/v1/sessions", "GET api/v1/classes", "POST api/v1/classes", "GET api/v1/subjects",
        "POST api/v1/subjects", "GET api/v1/teacher-assignments", "GET api/v1/assessment-components", "PUT api/v1/assessment-components",
        "GET api/v1/grading-schemes", "GET api/v1/assessments", "GET api/v1/results", "GET api/v1/results/my-children",
        "GET api/v1/dashboard/summary", "GET api/health", "GET api/v1/insights/options", "GET api/v1/insights/settings",
        "PUT api/v1/insights/settings", "GET api/v1/ai/status", "GET api/v1/ai/recommendations", "GET api/v1/interventions",
        "GET api/v1/ai/parent-reports", "GET api/v1/my-children", "GET api/v1/dashboard/learning", "GET api/v1/students",
        "POST api/v1/students", "GET api/v1/students/import/template",
        "POST api/v1/students/import/preview", "POST api/v1/students/import/commit", "GET api/v1/enrollments", "GET api/v1/parent-links", "GET api/v1/users", "POST api/v1/users",
        "GET api/v1/ai/orchestration/runs", "GET api/v1/ai/learning-paths", "GET api/v1/my-children/learning-paths",
        "GET api/v1/my-learning", "GET api/v1/me", "GET api/v1/me/assignments", "GET api/v1/audit-logs", "GET api/v1/audit-logs/options",
        "GET api/v1/notifications", "GET api/v1/notifications/unread-count", "POST api/v1/notifications/read-all",
    ];

    [PostgresFact]
    public async Task Every_endpoint_refuses_another_schools_ids()
    {
        var ids = await GreenfieldIdsAsync();
        var riverside = await fixture.SignInAsync(DevelopmentSeeder.Riverside.AdminEmail);
        var body = JsonSerializer.Serialize(new
        {
            termId = ids["termId"], schoolClassId = ids["schoolClassId"], subjectId = ids["subjectId"], studentId = ids["studentId"],
            topicId = ids["topicId"], academicSessionId = ids["sessionId"], teacherUserId = ids["teacherUserId"],
            parentUserId = ids["parentUserId"], studentIds = new[] { ids["studentId"] }, kind = "Diagnostic", name = "Sweep",
            title = "Sweep", maxScore = 10, status = "Completed", note = "sweep", startDate = "2026-12-01", workflow = "ClassTermReview", questions = new[] { new { maxMark = 10, topicId = ids["topicId"] } },
            email = "sweep@riverside.demo", password = "Sweep-Passw0rd!", fullName = "Sweep", token = "sweep", done = true,
        });

        var endpoints = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (Method: m, e.RoutePattern)))
            .Where(x => x.RoutePattern.RawText is { } raw && raw.TrimStart('/').StartsWith("api/", StringComparison.Ordinal))
            .ToList();
        Assert.True(endpoints.Count > 60, $"Only {endpoints.Count} endpoints found.");

        var failures = new List<string>();
        var checkedCount = 0;
        foreach (var (method, pattern) in endpoints)
        {
            var key = $"{method} {pattern.RawText!.TrimStart('/')}";
            // Identity's own-account endpoints (login, logout, manage/info) take no school ids; covered by AuthTests.
            if (pattern.RawText!.TrimStart('/').StartsWith("api/auth", StringComparison.Ordinal)) continue;
            var hasBody = method is "POST" or "PUT";
            if (pattern.Parameters.Count == 0 && OwnSchoolOnly.Contains(key)) continue;

            var url = "/" + string.Join("/", pattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
            {
                RoutePatternLiteralPart literal => literal.Content,
                RoutePatternSeparatorPart separator => separator.Content,
                RoutePatternParameterPart parameter => IdFor(parameter.Name, pattern.RawText!, ids)?.ToString()
                    ?? throw new InvalidOperationException($"{key}: no Greenfield id for route parameter '{parameter.Name}'. Add it to IdFor."),
                _ => throw new InvalidOperationException(key),
            }))));

            using var request = new HttpRequestMessage(new HttpMethod(method), url);
            if (hasBody && (key.Contains("/import/", StringComparison.Ordinal) || key.EndsWith("/scans", StringComparison.Ordinal)))
            {
                var form = new MultipartFormDataContent();
                form.Add(new StringContent("AdmissionNumber,Score\nGFC/2026/001,5\n"), "file", "scores.csv");
                request.Content = form;
            }
            else if (hasBody)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }
            var response = await riverside.SendAsync(request);
            checkedCount++;
            var status = (int)response.StatusCode;
            // An invite link needs its secret, not an id: without the right one it always answers 409.
            if (key.StartsWith("POST api/v1/invites/", StringComparison.Ordinal) && status == 409) continue;
            if (status is not (400 or 403 or 404))
            {
                failures.Add($"{key} -> {status} {await response.Content.ReadAsStringAsync()}".Trim());
            }
        }

        Assert.True(failures.Count == 0, "Endpoints that did not refuse Greenfield ids:\n" + string.Join("\n", failures));
        Assert.True(checkedCount > 40, $"Only {checkedCount} endpoints were checked.");
    }

    private static Guid? IdFor(string parameter, string route, IReadOnlyDictionary<string, Guid> ids) => parameter switch
    {
        "termId" => ids["termId"],
        "schoolClassId" => ids["schoolClassId"],
        "subjectId" => ids["subjectId"],
        "studentId" => ids["studentId"],
        "recommendationId" => ids["recommendationId"],
        "assessmentId" => ids["assessmentId"],
        "id" => route switch
        {
            _ when route.Contains("v1/scans/") => ids["scanId"],
            _ when route.Contains("notifications") => ids["notificationId"],
            _ when route.Contains("platform/schools") => ids["schoolId"],
            _ when route.Contains("orchestration/runs") => ids["runId"],
            _ when route.Contains("my-learning/activities") => ids["pathActivityId"],
            _ when route.Contains("learning-paths") => ids["learningPathId"],
            _ when route.Contains("sessions") => ids["sessionId"],
            _ when route.Contains("terms") => ids["termId"],
            _ when route.Contains("classes") => ids["schoolClassId"],
            _ when route.Contains("topics") => ids["topicId"],
            _ when route.Contains("subjects") => ids["subjectId"],
            _ when route.Contains("teacher-assignments") => ids["assignmentId"],
            _ when route.Contains("grading-schemes") => ids["gradingSchemeId"],
            _ when route.Contains("assessments") => ids["assessmentId"],
            _ when route.Contains("recommendations") => ids["recommendationId"],
            _ when route.Contains("interventions") => ids["interventionId"],
            _ when route.Contains("parent-reports") || route.Contains("my-children") => ids["parentReportId"],
            _ when route.Contains("ai/jobs") => ids["jobId"],
            _ when route.Contains("students") => ids["studentId"],
            _ when route.Contains("users/") => ids["teacherUserId"],
            _ when route.Contains("parent-links") => ids["parentLinkId"],
            _ => null,
        },
        _ => null,
    };

    /// <summary>Real Greenfield ids of every kind, creating a recommendation, parent report and job if the
    /// tests that run before this one have not.</summary>
    private async Task<Dictionary<string, Guid>> GreenfieldIdsAsync()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var school = await db.Schools.SingleAsync(s => s.Slug == DevelopmentSeeder.Greenfield.Slug);
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        tenant.Set(school.Id, null, SchoolRole.SchoolAdmin);

        var term = await db.Terms.FirstAsync();
        var schoolClass = await db.SchoolClasses.FirstAsync(c => c.Name == "JSS 2A");
        var subject = await db.Subjects.FirstAsync(s => s.Code == "MTH");
        var student = await db.Students.FirstAsync(s => s.AdmissionNumber == "GFC/2026/001");
        var teacherEmail = DevelopmentSeeder.Greenfield.TeacherEmail(1).ToUpperInvariant();
        var parentEmail = DevelopmentSeeder.Greenfield.ParentEmail(1).ToUpperInvariant();
        var teacher = await db.Users.FirstAsync(u => u.NormalizedEmail == teacherEmail);
        var parent = await db.Users.FirstAsync(u => u.NormalizedEmail == parentEmail);

        var recommendation = await db.AIRecommendations.FirstOrDefaultAsync();
        if (recommendation is null)
        {
            recommendation = new AIRecommendation
            {
                Agent = "teacher-intervention", PromptVersion = PromptLibrary.TeacherInterventionV1, Model = "sweep",
                TermId = term.Id, SchoolClassId = schoolClass.Id, SubjectId = subject.Id, Status = RecommendationStatus.Approved,
                OutputJson = "{}", EvidenceJson = "{}", CreatedAt = DateTimeOffset.UtcNow,
            };
            db.AIRecommendations.Add(recommendation);
        }

        // Not student 001: an approved report for parent 1's child would change what the parent report tests see.
        var reportStudent = await db.Students.FirstAsync(s => s.AdmissionNumber == "GFC/2026/002");
        var report = new ParentReport
        {
            TermId = term.Id, StudentId = reportStudent.Id, SchoolClassId = schoolClass.Id, PromptVersion = PromptLibrary.ParentInsightV1,
            Model = "sweep", Status = RecommendationStatus.Approved, OutputJson = "{}", EvidenceJson = "{}", CreatedAt = DateTimeOffset.UtcNow,
        };
        var job = new AiJob
        {
            Kind = AiJobKind.ParentReport, Status = AiJobStatus.Failed, RequestJson = "{}", RequestedByUserId = teacher.Id,
            RequestedByRole = SchoolRole.Teacher, CreatedAt = DateTimeOffset.UtcNow, Error = "sweep",
        };
        db.ParentReports.Add(report);
        db.AiJobs.Add(job);
        var notification = new Notification
        {
            RecipientUserId = teacher.Id, Type = NotificationType.AiDraftReady, Title = "Sweep", Message = "Sweep", Link = "/", SourceId = job.Id, CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Notifications.Add(notification);
        var scan = new ResultGen.Core.Scans.ScannedSheet
        {
            AssessmentId = (await db.Assessments.FirstAsync()).Id, FileName = "sweep.png", ContentType = "image/png", Content = [1], UploadedByUserId = teacher.Id,
        };
        db.ScannedSheets.Add(scan);
        await db.SaveChangesAsync();

        return new Dictionary<string, Guid>
        {
            ["schoolId"] = school.Id,
            ["termId"] = term.Id,
            ["sessionId"] = term.AcademicSessionId,
            ["schoolClassId"] = schoolClass.Id,
            ["subjectId"] = subject.Id,
            ["studentId"] = student.Id,
            ["topicId"] = (await db.Topics.FirstAsync(t => t.SubjectId == subject.Id)).Id,
            ["assignmentId"] = (await db.TeacherAssignments.FirstAsync()).Id,
            ["gradingSchemeId"] = (await db.GradingSchemes.FirstAsync()).Id,
            ["assessmentId"] = (await db.Assessments.FirstAsync()).Id,
            ["recommendationId"] = recommendation.Id,
            ["interventionId"] = (await db.Interventions.FirstAsync()).Id,
            ["parentReportId"] = report.Id,
            ["jobId"] = job.Id,
            ["scanId"] = scan.Id,
            ["notificationId"] = notification.Id,
            ["runId"] = (await db.OrchestrationRuns.FirstAsync()).Id,
            ["learningPathId"] = (await db.LearningPaths.FirstAsync()).Id,
            ["pathActivityId"] = (await db.LearningPathActivities.FirstAsync()).Id,
            ["parentLinkId"] = (await db.ParentStudentLinks.FirstAsync()).Id,
            ["teacherUserId"] = teacher.Id,
            ["parentUserId"] = parent.Id,
        };
    }
}

[Collection(PostgresCollection.Name)]
public sealed class SecurityHeaderTests(PostgresApiFixture fixture)
{
    [PostgresFact]
    public async Task Every_response_has_security_headers_including_errors()
    {
        var anonymous = fixture.Factory.CreateClient();
        foreach (var path in new[] { "/api/health", "/api/v1/students", "/api/v1/does-not-exist" })
        {
            var response = await anonymous.GetAsync(path);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        }
    }
}
