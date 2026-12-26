using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public sealed record ClassRef(Guid Id, string Name);

public sealed record StudentDto(
    Guid Id,
    string AdmissionNumber,
    string FirstName,
    string LastName,
    Gender Gender,
    DateOnly? DateOfBirth,
    string PseudonymCode,
    ClassRef? CurrentClass,
    bool HasLogin);

public sealed record StudentQuery(string? Search, Guid? SchoolClassId, int? Page, int? PageSize);

public sealed record CreateStudentRequest(
    string AdmissionNumber,
    string FirstName,
    string LastName,
    Gender Gender,
    DateOnly? DateOfBirth,
    Guid? SchoolClassId);

public sealed record UpdateStudentRequest(
    string AdmissionNumber, string FirstName, string LastName, Gender Gender, DateOnly? DateOfBirth);

public sealed class CreateStudentRequestValidator : AbstractValidator<CreateStudentRequest>
{
    public CreateStudentRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.AdmissionNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Gender).IsInEnum();
        RuleFor(x => x.DateOfBirth)
            .LessThan(_ => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            .When(x => x.DateOfBirth is not null)
            .WithMessage("Date of birth must be in the past.");
    }
}

public sealed class UpdateStudentRequestValidator : AbstractValidator<UpdateStudentRequest>
{
    public UpdateStudentRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.AdmissionNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Gender).IsInEnum();
        RuleFor(x => x.DateOfBirth)
            .LessThan(_ => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            .When(x => x.DateOfBirth is not null)
            .WithMessage("Date of birth must be in the past.");
    }
}

public sealed class StudentService(
    IResultGenDbContext db,
    ITenantContext tenant,
    IValidator<CreateStudentRequest> createValidator,
    IValidator<UpdateStudentRequest> updateValidator)
{
    public async Task<PagedResult<StudentDto>> ListAsync(StudentQuery query, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalise(query.Page, query.PageSize);
        var students = db.VisibleStudents(tenant).AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            students = students.Where(s =>
                EF.Functions.Like(s.FirstName.ToLower(), pattern.ToLower()) ||
                EF.Functions.Like(s.LastName.ToLower(), pattern.ToLower()) ||
                EF.Functions.Like(s.AdmissionNumber.ToLower(), pattern.ToLower()));
        }

        if (query.SchoolClassId is { } classId)
        {
            students = students.Where(s => s.Enrollments.Any(e => e.SchoolClassId == classId && e.AcademicSession!.IsCurrent));
        }

        var total = await students.CountAsync(ct);
        var items = await Project(students
                .OrderBy(s => s.LastName).ThenBy(s => s.FirstName).ThenBy(s => s.AdmissionNumber)
                .Skip((page - 1) * pageSize).Take(pageSize))
            .ToListAsync(ct);

        return new PagedResult<StudentDto>(items, page, pageSize, total);
    }

    public async Task<StudentDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.VisibleStudents(tenant).AsNoTracking().Where(s => s.Id == id)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(Student), id);

    public async Task<StudentDto> CreateAsync(CreateStudentRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        await createValidator.ValidateRequestAsync(request, ct);
        var admissionNumber = request.AdmissionNumber.Trim();
        await EnsureAdmissionNumberIsFreeAsync(admissionNumber, null, ct);

        var student = new Student
        {
            AdmissionNumber = admissionNumber,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Gender = request.Gender,
            DateOfBirth = request.DateOfBirth,
            PseudonymCode = await NextPseudonymCodeAsync(ct),
        };
        db.Students.Add(student);

        if (request.SchoolClassId is { } classId)
        {
            _ = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Id == classId, ct)
                ?? throw new NotFoundException(nameof(SchoolClass), classId);
            var sessionId = await db.AcademicSessions.Where(s => s.IsCurrent).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
                ?? throw new ConflictException("There is no current session to enrol the student in.");
            db.Enrollments.Add(new Enrollment { StudentId = student.Id, SchoolClassId = classId, AcademicSessionId = sessionId });
        }

        db.AuditLogs.Add(AuditLog.Create(tenant, "student.created", nameof(Student), student.Id,
            new { student.AdmissionNumber }));
        await db.SaveChangesAsync(ct);
        return await GetAsync(student.Id, ct);
    }

    public async Task<StudentDto> UpdateAsync(Guid id, UpdateStudentRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        await updateValidator.ValidateRequestAsync(request, ct);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException(nameof(Student), id);
        var admissionNumber = request.AdmissionNumber.Trim();
        await EnsureAdmissionNumberIsFreeAsync(admissionNumber, id, ct);

        student.AdmissionNumber = admissionNumber;
        student.FirstName = request.FirstName.Trim();
        student.LastName = request.LastName.Trim();
        student.Gender = request.Gender;
        student.DateOfBirth = request.DateOfBirth;
        db.AuditLogs.Add(AuditLog.Create(tenant, "student.updated", nameof(Student), student.Id));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task EnsureAdmissionNumberIsFreeAsync(string admissionNumber, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Students.AnyAsync(s => s.AdmissionNumber == admissionNumber && s.Id != exceptId, ct))
        {
            throw new ConflictException($"Admission number {admissionNumber} is already in use.");
        }
    }

    /// <summary>Next free "S-n" code in this school, starting at S-101.</summary>
    private async Task<string> NextPseudonymCodeAsync(CancellationToken ct) => PseudonymCodes.Format(await HighestPseudonymNumberAsync(db, ct) + 1);

    internal static async Task<int> HighestPseudonymNumberAsync(IResultGenDbContext db, CancellationToken ct)
    {
        var codes = await db.Students.Select(s => s.PseudonymCode).ToListAsync(ct);
        var highest = codes
            .Select(c => int.TryParse(c.AsSpan(2), out var n) ? n : 0)
            .DefaultIfEmpty(100)
            .Max();
        return Math.Max(highest, 100);
    }

    private IQueryable<StudentDto> Project(IQueryable<Student> students) =>
        students.Select(s => new StudentDto(
            s.Id,
            s.AdmissionNumber,
            s.FirstName,
            s.LastName,
            s.Gender,
            s.DateOfBirth,
            s.PseudonymCode,
            s.Enrollments
                .Where(e => e.AcademicSession!.IsCurrent)
                .Select(e => new ClassRef(e.SchoolClassId, e.SchoolClass!.Name))
                .FirstOrDefault(),
            s.UserId != null));
}

public static class PseudonymCodes
{
    public static string Format(int number) => $"S-{number}";
}
