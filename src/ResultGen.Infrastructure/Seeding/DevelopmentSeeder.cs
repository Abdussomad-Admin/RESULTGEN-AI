using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Assessments;
using ResultGen.Core.Academic;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// Fictional demo data for development and tests (FR-2.6). Idempotent: a school whose slug already exists
/// is left alone, and users are matched by email. Every person and school here is invented.
/// </summary>
public sealed class DevelopmentSeeder(
    ResultGenDbContext db,
    TenantContext tenant,
    UserManager<AppUser> userManager,
    IConfiguration configuration,
    ResultService results,
    ReleaseService releases,
    ILogger<DevelopmentSeeder> logger)
{
    public const string PasswordConfigKey = "Seed:DemoPassword";

    public static readonly SchoolSeed Greenfield = new("Greenfield College", "greenfield-college", "greenfield.demo", "GFC", 2026);
    public static readonly SchoolSeed Riverside = new("Riverside Academy", "riverside-academy", "riverside.demo", "RSA", 7331);

    public sealed record SchoolSeed(string Name, string Slug, string EmailDomain, string AdmissionPrefix, int RandomSeed)
    {
        public string AdminEmail => $"admin@{EmailDomain}";
        public string TeacherEmail(int n) => $"teacher{n}@{EmailDomain}";
        public string ParentEmail(int n) => $"parent{n}@{EmailDomain}";
        public string StudentEmail(int n) => $"student{n}@{EmailDomain}";
    }

    private static readonly (string Name, string Code)[] SubjectSeeds =
    [
        ("Mathematics", "MTH"),
        ("English Language", "ENG"),
        ("Basic Science", "BSC"),
        ("Social Studies", "SOS"),
        ("Civic Education", "CVE"),
    ];

    private static readonly string[] FemaleFirstNames =
    [
        "Adaeze", "Aisha", "Amaka", "Bisola", "Chiamaka", "Chioma", "Damilola", "Ebere", "Fatima", "Funmilayo",
        "Halima", "Ifeoma", "Kemi", "Khadija", "Ngozi", "Nkechi", "Oluwaseun", "Ronke", "Temitope", "Zainab",
    ];

    private static readonly string[] MaleFirstNames =
    [
        "Abubakar", "Adebayo", "Chidi", "Chinedu", "Emeka", "Ibrahim", "Ikenna", "Kelechi", "Musa", "Nnamdi",
        "Obinna", "Olumide", "Segun", "Tunde", "Uche", "Usman", "Yakubu", "Yusuf", "Babatunde", "Kayode",
    ];

    private static readonly string[] LastNames =
    [
        "Adeyemi", "Okafor", "Bello", "Eze", "Ogunleye", "Nwosu", "Abdullahi", "Okonkwo", "Balogun", "Ibekwe",
        "Suleiman", "Adebayo", "Obi", "Lawal", "Chukwu", "Afolabi", "Danjuma", "Nwankwo", "Oyelaran", "Umar",
        "Akinola", "Ezeani", "Garba", "Olatunji", "Onyeka",
    ];

    public Task SeedAsync(CancellationToken ct = default) => SeedAsync([Greenfield, Riverside], ct);

    public async Task SeedAsync(IEnumerable<SchoolSeed> schools, CancellationToken ct = default)
    {
        var password = configuration[PasswordConfigKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "{Key} is not set, so demo users are not seeded. Set it with dotnet user-secrets.", PasswordConfigKey);
        }

        foreach (var school in schools) await SeedSchoolAsync(school, password, ct);
    }

    private async Task SeedSchoolAsync(SchoolSeed seed, string? password, CancellationToken ct)
    {
        var existing = await db.Schools.FirstOrDefaultAsync(s => s.Slug == seed.Slug, ct);
        if (existing is not null)
        {
            logger.LogInformation("Seed: {School} already exists, skipped.", seed.Name);

            // Databases created before Day 3 still get the assessment demo data, once.
            tenant.Set(existing.Id, null, null);
            await AssessmentSeed.SeedAsync(db, seed.RandomSeed, logger, seed.Name, ct);
            await SeedInterventionAsync(seed, ct);
            if (!string.IsNullOrWhiteSpace(password)) await SeedStudentLoginsAsync(seed, password, ct);
            await PublishAsync(seed, ct);
            await ReleaseAsync(seed, ct);
            return;
        }

        var random = new Random(seed.RandomSeed);
        var school = new School { Name = seed.Name, Slug = seed.Slug };
        db.Schools.Add(school);
        await db.SaveChangesAsync(ct);

        // From here every school-owned row is stamped with this school by the SaveChanges interceptor.
        tenant.Set(school.Id, null, null);

        var session = new AcademicSession
        {
            Name = "2026/2027",
            StartDate = new DateOnly(2026, 9, 14),
            EndDate = new DateOnly(2027, 7, 23),
            IsCurrent = true,
        };
        db.AcademicSessions.Add(session);
        db.Terms.AddRange(
            new Term { AcademicSessionId = session.Id, Name = TermName.First, StartDate = new DateOnly(2026, 9, 14), EndDate = new DateOnly(2026, 12, 18), IsCurrent = true },
            new Term { AcademicSessionId = session.Id, Name = TermName.Second, StartDate = new DateOnly(2027, 1, 11), EndDate = new DateOnly(2027, 4, 9) },
            new Term { AcademicSessionId = session.Id, Name = TermName.Third, StartDate = new DateOnly(2027, 4, 26), EndDate = new DateOnly(2027, 7, 23) });

        var jss2A = new SchoolClass { Name = "JSS 2A", Level = "JSS 2" };
        var jss2B = new SchoolClass { Name = "JSS 2B", Level = "JSS 2" };
        db.SchoolClasses.AddRange(jss2A, jss2B);

        var subjects = SubjectSeeds.Select(s => new Subject { Name = s.Name, Code = s.Code }).ToList();
        db.Subjects.AddRange(subjects);

        var students = new List<Student>();
        for (var i = 1; i <= 40; i++)
        {
            var isFemale = random.Next(2) == 0;
            var student = new Student
            {
                AdmissionNumber = $"{seed.AdmissionPrefix}/2026/{i:000}",
                FirstName = isFemale
                    ? FemaleFirstNames[random.Next(FemaleFirstNames.Length)]
                    : MaleFirstNames[random.Next(MaleFirstNames.Length)],
                LastName = LastNames[random.Next(LastNames.Length)],
                Gender = isFemale ? Gender.Female : Gender.Male,
                DateOfBirth = new DateOnly(2013, 1, 1).AddDays(random.Next(0, 600)),
                PseudonymCode = PseudonymCodes.Format(100 + i),
            };
            students.Add(student);
            db.Enrollments.Add(new Enrollment
            {
                StudentId = student.Id,
                SchoolClassId = i <= 20 ? jss2A.Id : jss2B.Id,
                AcademicSessionId = session.Id,
            });
        }

        db.Students.AddRange(students);
        await db.SaveChangesAsync(ct);

        await AssessmentSeed.SeedAsync(db, seed.RandomSeed, logger, seed.Name, ct);

        if (password is null)
        {
            logger.LogInformation("Seed: {School} created without users.", seed.Name);
            return;
        }

        var admin = await CreateMemberAsync(seed.AdminEmail, $"{seed.Name} Admin", SchoolRole.SchoolAdmin, password);
        var teacher1 = await CreateMemberAsync(seed.TeacherEmail(1), random.Next(2) == 0 ? "Mrs. Folake Adeyemi" : "Mr. Ifeanyi Okeke", SchoolRole.Teacher, password);
        var teacher2 = await CreateMemberAsync(seed.TeacherEmail(2), random.Next(2) == 0 ? "Mr. Sani Mohammed" : "Mrs. Grace Ekanem", SchoolRole.Teacher, password);
        var parent1 = await CreateMemberAsync(seed.ParentEmail(1), $"Parent of {students[0].FirstName} {students[0].LastName}", SchoolRole.Parent, password);
        var parent2 = await CreateMemberAsync(seed.ParentEmail(2), $"Parent of {students[25].FirstName} {students[25].LastName}", SchoolRole.Parent, password);

        // Teacher 1: Mathematics and Basic Science in both classes.
        // Teacher 2: English, Social Studies and Civic Education in JSS 2A only, so their scope is visibly smaller.
        foreach (var schoolClass in new[] { jss2A, jss2B })
        {
            foreach (var code in new[] { "MTH", "BSC" })
            {
                db.TeacherAssignments.Add(Assignment(teacher1, schoolClass, subjects.Single(s => s.Code == code), session));
            }
        }

        foreach (var code in new[] { "ENG", "SOS", "CVE" })
        {
            db.TeacherAssignments.Add(Assignment(teacher2, jss2A, subjects.Single(s => s.Code == code), session));
        }

        // Parent 1 has two children (one in each class); parent 2 has one.
        db.ParentStudentLinks.AddRange(
            new ParentStudentLink { ParentUserId = parent1.Id, StudentId = students[0].Id },
            new ParentStudentLink { ParentUserId = parent1.Id, StudentId = students[30].Id },
            new ParentStudentLink { ParentUserId = parent2.Id, StudentId = students[25].Id });

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed: {School} created with 40 students and 5 users (admin {Admin}).", seed.Name, admin.Email);
        await SeedInterventionAsync(seed, ct);
        await SeedStudentLoginsAsync(seed, password, ct);
        await PublishAsync(seed, ct);
        await ReleaseAsync(seed, ct);
    }

    /// <summary>student1 and student2 are the first two students of JSS 2A (student1 is parent1's child).</summary>
    private async Task SeedStudentLoginsAsync(SchoolSeed seed, string password, CancellationToken ct)
    {
        for (var n = 1; n <= 2; n++)
        {
            var number = $"{seed.AdmissionPrefix}/2026/{n:000}";
            var student = await db.Students.FirstOrDefaultAsync(s => s.AdmissionNumber == number && s.UserId == null, ct);
            if (student is null || await userManager.FindByEmailAsync(seed.StudentEmail(n)) is not null) continue;
            student.UserId = (await CreateMemberAsync(seed.StudentEmail(n), $"{student.FirstName} {student.LastName}", SchoolRole.Student, password)).Id;
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>Releases the science check once, so the demo's student and parent have a notification to open. A teacher who takes it
    /// back is not overruled at the next start.</summary>
    private async Task ReleaseAsync(SchoolSeed seed, CancellationToken ct)
    {
        if (seed != Greenfield || !configuration.GetValue("Seed:PublishResults", true) || await db.AuditLogs.AnyAsync(l => l.Action == "assessment.released", ct)) return;
        var check = await db.Assessments.Where(a => db.AssessmentQuestions.Any(q => q.AssessmentId == a.Id)).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
        if (check is null) return;

        tenant.Set(tenant.SchoolId, null, SchoolRole.SchoolAdmin);
        await releases.ReleaseAsync(check.Value, ct);
        tenant.Set(tenant.SchoolId, null, null);
    }

    /// <summary>Publishes JSS 2A once, so the demo's parents and students have results to open. Tests switch it off
    /// (Seed:PublishResults=false). A class an admin already published or unpublished is left alone.</summary>
    private async Task PublishAsync(SchoolSeed seed, CancellationToken ct)
    {
        if (seed != Greenfield || !configuration.GetValue("Seed:PublishResults", true)) return;
        var termId = await db.Terms.Where(t => t.IsCurrent).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        var classId = await db.SchoolClasses.Where(c => c.Name == "JSS 2A").Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        if (termId is null || classId is null || await db.ResultSheets.AnyAsync(r => r.TermId == termId && r.SchoolClassId == classId, ct)) return;

        tenant.Set(tenant.SchoolId, null, SchoolRole.SchoolAdmin);
        await results.PublishAsync(termId.Value, classId.Value, ct);
        tenant.Set(tenant.SchoolId, null, null);
        logger.LogInformation("Seed: published the JSS 2A results.");
    }

    /// <summary>The fictional intervention and AI workflow runs, for Greenfield only (Riverside stays a plain second school).</summary>
    private async Task SeedInterventionAsync(SchoolSeed seed, CancellationToken ct)
    {
        if (seed != Greenfield) return;
        var teacherEmail = seed.TeacherEmail(1).ToUpperInvariant();
        var teacherId = await db.Users.Where(u => u.NormalizedEmail == teacherEmail).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
        await InterventionSeed.SeedAsync(db, teacherId, logger, ct);
        await QuestionSeed.SeedAsync(db, seed.RandomSeed, logger, ct);
        if (teacherId is { } teacher) await OrchestrationSeed.SeedAsync(db, tenant.SchoolId!.Value, teacher, configuration, logger, ct);
    }

    private static TeacherAssignment Assignment(AppUser teacher, SchoolClass schoolClass, Subject subject, AcademicSession session) =>
        new()
        {
            TeacherUserId = teacher.Id,
            SchoolClassId = schoolClass.Id,
            SubjectId = subject.Id,
            AcademicSessionId = session.Id,
        };

    private async Task<AppUser> CreateMemberAsync(string email, string fullName, SchoolRole role, string password)
    {
        var user = await userManager.FindByEmailAsync(email)
            ?? await CreateUserAsync(email, fullName, password);
        db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = role });
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<AppUser> CreateUserAsync(string email, string fullName, string password)
    {
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
        };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not seed {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }

        return user;
    }
}
