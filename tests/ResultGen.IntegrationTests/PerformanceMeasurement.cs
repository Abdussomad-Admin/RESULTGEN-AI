using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ResultGen.Core.Academic;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;
using ResultGen.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace ResultGen.IntegrationTests;

/// <summary>Runs only with RUN_PERF=1. Use a Release build: dotnet test -c Release.</summary>
public sealed class PerfFactAttribute : FactAttribute
{
    public PerfFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_PERF") != "1") Skip = "Performance measurement is opt-in: set RUN_PERF=1 and use -c Release.";
        else if (!TestDatabase.IsConfigured) Skip = TestDatabase.SkipReason;
    }
}

/// <summary>
/// Day 6 performance measurement (docs/08-quality/performance.md): one fictional school with 1,000 students in
/// 25 classes, 5 subjects, CA and Exam with 4 topics each (about 40,000 topic scores), in its own database
/// (resultgen_perf, dropped afterwards). Times complete API requests, one at a time, through the in-memory test
/// server against real PostgreSQL: routing, sign-in, SQL, calculation and JSON, but no network and no browser.
/// It reports numbers; the only assertion is that every request succeeds.
/// </summary>
public sealed class PerformanceMeasurement(ITestOutputHelper output)
{
    private const string PerfDatabase = "resultgen_perf";
    private const int Classes = 25;
    private const int StudentsPerClass = 40;

    [PerfFact]
    public async Task Measure_a_school_with_1000_students()
    {
        var connection = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!) { Database = PerfDatabase }.ConnectionString;
        await TestDatabase.RecreateAsync(connection); // before the API starts, see RecreateAsync
        await using var factory = new ApiFactory(connection);
        try
        {
            var seedWatch = Stopwatch.StartNew();
            await SeedAsync(factory, DevelopmentSeeder.Greenfield);
            var seedSeconds = seedWatch.Elapsed.TotalSeconds;
            await MeasureAsync(factory, seedSeconds);
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().Database.EnsureDeletedAsync();
        }
    }

    /// <summary>Three schools with 1,000 students each, first with 50 and then 100 people using the app at once. Each person opens a
    /// random page, waits about a second and opens the next, like a k6 virtual user with sleep(1). The load generator, the API and
    /// PostgreSQL share one laptop.</summary>
    [PerfFact]
    public async Task Measure_three_schools_with_many_users()
    {
        var connection = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!) { Database = PerfDatabase }.ConnectionString;
        await TestDatabase.RecreateAsync(connection);
        await using var factory = new ApiFactory(connection);
        try
        {
            DevelopmentSeeder.SchoolSeed[] schools = [DevelopmentSeeder.Greenfield, DevelopmentSeeder.Riverside, new("Hilltop School", "hilltop-school", "hilltop.demo", "HTS", 911)];
            foreach (var school in schools) await SeedAsync(factory, school);

            var people = new List<(HttpClient Client, List<(string Name, string Url)> Pages)>();
            foreach (var school in schools)
            {
                var admin = await SignInAsync(factory, school.AdminEmail);
                var term = (Guid)(await admin.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
                var classes = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Select(c => (Guid)c!["id"]!).Take(10).ToList();
                var students = (await admin.GetFromJsonAsync<JsonNode>("/api/v1/students?page=1&pageSize=50"))!["items"]!.AsArray().Select(s => (Guid)s!["id"]!).ToList();
                foreach (var schoolClass in classes) (await admin.PostAsync($"/api/v1/results/{term}/{schoolClass}/publish", null)).EnsureSuccessStatusCode();
                var shared = classes.Select(c => ("Results page of a class", $"/api/v1/results/{term}/{c}"))
                    .Concat(students.Take(20).Select(s => ("One student's progress", $"/api/v1/students/{s}/progress"))).ToList();
                people.Add((admin, [.. shared, .. Enumerable.Repeat(("Dashboard summary", "/api/v1/dashboard/summary"), 10),
                    .. Enumerable.Repeat(("Student list", "/api/v1/students?page=1&pageSize=25"), 10)]));
                var card = (await admin.GetFromJsonAsync<JsonNode>($"/api/v1/results/{term}/{classes[0]}"))!["students"]!.AsArray().Select(r => (Guid)r!["studentId"]!).Take(10);
                people.Add((admin, card.Select(s => ("Report card PDF", $"/api/v1/report-cards/{term}/{s}.pdf")).ToList()));
                var teacher = await SignInAsync(factory, school.TeacherEmail(1));
                people.Add((teacher, [.. Enumerable.Repeat(("Teacher learning cards", "/api/v1/dashboard/learning"), 3), ("Dashboard summary", "/api/v1/dashboard/summary")]));
            }

            foreach (var page in people.SelectMany(p => p.Pages.DistinctBy(x => x.Name).Select(x => (p.Client, x.Url)))) (await page.Client.GetAsync(page.Url)).EnsureSuccessStatusCode();

            var report = new StringBuilder($"# Load run {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC\n\n- Data: 3 schools, 3,000 students, 75 classes, 5 subjects each\n- {Environment.ProcessorCount} logical processors; load generator, API (in memory, no network) and PostgreSQL on the same laptop\n\n");
            foreach (var users in new[] { 50, 100 })
            {
                var times = new System.Collections.Concurrent.ConcurrentBag<(string Name, double Ms, bool Ok)>();
                var end = Stopwatch.StartNew();
                await Task.WhenAll(Enumerable.Range(0, users).Select(n => Task.Run(async () =>
                {
                    var random = new Random(n);
                    var (client, pages) = people[n % people.Count];
                    await Task.Delay(random.Next(1000)); // not everybody in the same instant
                    while (end.Elapsed < TimeSpan.FromSeconds(20))
                    {
                        var (name, url) = pages[random.Next(pages.Count)];
                        var watch = Stopwatch.StartNew();
                        using var response = await client.GetAsync(url);
                        await response.Content.ReadAsByteArrayAsync();
                        times.Add((name, watch.Elapsed.TotalMilliseconds, response.IsSuccessStatusCode));
                        await Task.Delay(500 + random.Next(1000));
                    }
                })));
                var seconds = end.Elapsed.TotalSeconds;
                report.Append($"## {users} users at once: {times.Count} requests in {seconds:0} s ({times.Count / seconds:0} per second), {times.Count(t => !t.Ok)} failed\n\n| Request | Samples | p50 | p95 | Max |\n|---|---|---|---|---|\n");
                foreach (var group in times.GroupBy(t => t.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var sorted = group.Select(t => t.Ms).Order().ToList();
                    double P(double q) => sorted[(int)Math.Ceiling(q * sorted.Count) - 1];
                    report.Append($"| {group.Key} | {sorted.Count} | {P(0.5):0} ms | {P(0.95):0} ms | {sorted[^1]:0} ms |\n");
                }

                report.Append('\n');
                Assert.All(times, t => Assert.True(t.Ok, t.Name));
            }

            // One student file with 2,000 rows, the most a file may have: check it, then save it.
            var csv = new StringBuilder((await (await people[^3].Client.GetAsync("/api/v1/students/import/template?format=Csv")).Content.ReadAsStringAsync()).Split('\n')[0].Trim('\uFEFF', '\r')).AppendLine();
            for (var i = 0; i < 2000; i++) csv.AppendLine($"NEW/{i + 1:0000},Pupil{i},Fictional,{(i % 2 == 0 ? "Female" : "Male")},2014-01-01,JSS 1A");
            foreach (var step in new[] { "preview", "commit" })
            {
                using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv.ToString())), "file", "students.csv" } };
                var watch = Stopwatch.StartNew();
                using var response = await people[^3].Client.PostAsync($"/api/v1/students/import/{step}", form);
                var body = await response.Content.ReadAsStringAsync();
                Assert.True(response.IsSuccessStatusCode, body[..Math.Min(500, body.Length)]);
                report.Append($"- Import of 2,000 students, {step}: {watch.Elapsed.TotalSeconds:0.0} s\n");
            }

            output.WriteLine(report.ToString());
            await File.WriteAllTextAsync(Path.Combine(AiEvaluation.RepoRoot(), "docs", "08-quality", "perf-results", $"{DateTime.UtcNow:yyyy-MM-dd-HHmm}-load.md"), report.ToString());
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ResultGenDbContext>().Database.EnsureDeletedAsync();
        }
    }

    private async Task MeasureAsync(ApiFactory factory, double seedSeconds)
    {
        var admin = await SignInAsync(factory, DevelopmentSeeder.Greenfield.AdminEmail);
        var teacher = await SignInAsync(factory, DevelopmentSeeder.Greenfield.TeacherEmail(1));
        var term = (Guid)(await admin.GetFromJsonAsync<JsonNode>("/api/v1/dashboard/summary"))!["currentTerm"]!["id"]!;
        var classes = (await admin.GetFromJsonAsync<JsonArray>("/api/v1/classes"))!.Select(c => (Guid)c!["id"]!).ToList();
        var options = (await admin.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!
            .Select(o => (Class: (Guid)o!["schoolClassId"]!, Subject: (Guid)o["subjectId"]!)).ToList();
        var mine = (await teacher.GetFromJsonAsync<JsonArray>($"/api/v1/insights/options?termId={term}"))!
            .Select(o => (Class: (Guid)o!["schoolClassId"]!, Subject: (Guid)o["subjectId"]!)).ToList();
        List<Guid> students;
        int scoreRows;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
            var school = await db.Schools.SingleAsync(s => s.Slug == DevelopmentSeeder.Greenfield.Slug);
            students = await db.Students.IgnoreQueryFilters().Where(s => s.SchoolId == school.Id).OrderBy(s => s.AdmissionNumber).Select(s => s.Id).ToListAsync();
            scoreRows = await db.SectionScores.IgnoreQueryFilters().CountAsync(s => s.SchoolId == school.Id);
        }

        var rows = new List<string>();
        async Task Time(string name, int count, Func<int, Task<HttpResponseMessage>> call, bool warmUp = true)
        {
            if (warmUp) (await call(0)).EnsureSuccessStatusCode();
            var times = new List<double>();
            for (var i = 0; i < count; i++)
            {
                var watch = Stopwatch.StartNew();
                using var response = await call(i);
                await response.Content.ReadAsByteArrayAsync();
                times.Add(watch.Elapsed.TotalMilliseconds);
                Assert.True(response.IsSuccessStatusCode, $"{name}: {(int)response.StatusCode}");
            }
            times.Sort();
            double P(double q) => times[Math.Min(times.Count - 1, (int)Math.Ceiling(q * times.Count) - 1)];
            var row = $"| {name} | {count} | {P(0.5):0} ms | {P(0.95):0} ms | {times[^1]:0} ms | {times.Sum() / 1000:0.0} s |";
            rows.Add(row);
            output.WriteLine(row);
        }

        await Time("Admin dashboard: summary", 30, _ => admin.GetAsync("/api/v1/dashboard/summary"));
        await Time("Admin dashboard: learning cards (all 125 class-subjects)", 10, _ => admin.GetAsync("/api/v1/dashboard/learning"));
        await Time("Teacher dashboard: learning cards", 20, _ => teacher.GetAsync("/api/v1/dashboard/learning"));
        await Time("Student list, first page", 30, _ => admin.GetAsync("/api/v1/students?page=1&pageSize=25"));
        await Time("Class results, calculated live (40 students, 5 subjects)", 50, i => admin.GetAsync($"/api/v1/results/{term}/{classes[i % Classes]}"));
        await Time("Class insights, one subject (admin)", 50, i => admin.GetAsync($"/api/v1/insights/classes/{term}/{options[i * 7 % options.Count].Class}/{options[i * 7 % options.Count].Subject}"));
        await Time("Class insights, one subject (teacher)", 30, i => teacher.GetAsync($"/api/v1/insights/classes/{term}/{mine[i % mine.Count].Class}/{mine[i % mine.Count].Subject}"));
        await Time("Student insights, all subjects", 30, i => admin.GetAsync($"/api/v1/insights/students/{term}/{students[i * 31 % students.Count]}"));
        await Time("Publish a class (calculate and freeze), all 25 classes", Classes, i => admin.PostAsync($"/api/v1/results/{term}/{classes[i]}/publish", null), warmUp: false);
        await Time("Class results, published snapshot", 50, i => admin.GetAsync($"/api/v1/results/{term}/{classes[i % Classes]}"));
        await Time("Report card PDF", 20, i => admin.GetAsync($"/api/v1/report-cards/{term}/{students[i * 41 % students.Count]}.pdf"));

#if DEBUG
        const string build = "Debug (use Release for real numbers)";
#else
        const string build = "Release";
#endif
        var text = new StringBuilder()
            .AppendLine($"# Performance run {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").AppendLine()
            .AppendLine($"- Data: {students.Count} students, {Classes} classes, 5 subjects, {scoreRows} topic scores; seeded in {seedSeconds:0} s")
            .AppendLine($"- Build: {build}; {Environment.ProcessorCount} logical processors; one request at a time; in-memory test server, local PostgreSQL")
            .AppendLine()
            .AppendLine("| Request | Samples | p50 | p95 | Max | Total |").AppendLine("|---|---|---|---|---|---|")
            .AppendJoin(Environment.NewLine, rows).AppendLine().ToString();
        var folder = Path.Combine(AiEvaluation.RepoRoot(), "docs", "08-quality", "perf-results");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, $"{DateTime.UtcNow:yyyy-MM-dd-HHmm}.md"), text);
    }

    private static async Task<HttpClient> SignInAsync(ApiFactory factory, string email)
    {
        var client = factory.CreateHttpsClient();
        (await PostgresApiFixture.TryLoginAsync(client, email, ApiFactory.SeedPassword)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>Creates the big school under Greenfield's slug first, so the normal seeder then adds topics,
    /// assessments and scores to it with the same rules as the demo data.</summary>
    private static async Task SeedAsync(ApiFactory factory, DevelopmentSeeder.SchoolSeed seed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResultGenDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var school = new School { Name = seed.Name, Slug = seed.Slug };
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        tenant.Set(school.Id, null, null);

        var session = new AcademicSession { Name = "2026/2027", StartDate = new(2026, 9, 14), EndDate = new(2027, 7, 23), IsCurrent = true };
        db.AcademicSessions.Add(session);
        db.Terms.Add(new Term { AcademicSessionId = session.Id, Name = TermName.First, StartDate = new(2026, 9, 14), EndDate = new(2026, 12, 18), IsCurrent = true });
        var subjects = new[] { ("Mathematics", "MTH"), ("English Language", "ENG"), ("Basic Science", "BSC"), ("Social Studies", "SOS"), ("Civic Education", "CVE") }
            .Select(s => new Subject { Name = s.Item1, Code = s.Item2 }).ToList();
        db.Subjects.AddRange(subjects);
        var classes = Enumerable.Range(0, Classes).Select(i => new SchoolClass { Name = $"JSS {i / 9 + 1}{(char)('A' + i % 9)}", Level = $"JSS {i / 9 + 1}" }).ToList();
        db.SchoolClasses.AddRange(classes);
        for (var n = 0; n < Classes * StudentsPerClass; n++)
        {
            var student = new Student
            {
                AdmissionNumber = $"{seed.AdmissionPrefix}/2026/{n + 1:0000}", FirstName = $"Student{n + 1}", LastName = $"Fictional{n % 97}",
                Gender = n % 2 == 0 ? Gender.Female : Gender.Male, PseudonymCode = PseudonymCodes.Format(100 + n),
            };
            db.Students.Add(student);
            db.Enrollments.Add(new Enrollment { StudentId = student.Id, SchoolClassId = classes[n / StudentsPerClass].Id, AcademicSessionId = session.Id });
        }
        await db.SaveChangesAsync();

        var admin = await UserAsync(db, users, seed.AdminEmail, SchoolRole.SchoolAdmin);
        var teacher = await UserAsync(db, users, seed.TeacherEmail(1), SchoolRole.Teacher);
        foreach (var schoolClass in classes.Take(4))
            db.TeacherAssignments.Add(new TeacherAssignment { TeacherUserId = teacher.Id, SchoolClassId = schoolClass.Id, SubjectId = subjects[0].Id, AcademicSessionId = session.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync([seed]);
        await db.Database.ExecuteSqlRawAsync("ANALYZE");
    }

    private static async Task<AppUser> UserAsync(ResultGenDbContext db, UserManager<AppUser> users, string email, SchoolRole role)
    {
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = $"Perf {role}" };
        Assert.True((await users.CreateAsync(user, ApiFactory.SeedPassword)).Succeeded);
        db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = role });
        await db.SaveChangesAsync();
        return user;
    }
}
