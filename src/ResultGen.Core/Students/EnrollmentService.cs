using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public sealed record EnrollmentDto(
    Guid Id, Guid StudentId, string StudentName, Guid SchoolClassId, string ClassName, Guid AcademicSessionId, string SessionName);

public sealed record EnrollStudentRequest(Guid StudentId, Guid SchoolClassId, Guid AcademicSessionId);

public sealed class EnrollStudentRequestValidator : AbstractValidator<EnrollStudentRequest>
{
    public EnrollStudentRequestValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.SchoolClassId).NotEmpty();
        RuleFor(x => x.AcademicSessionId).NotEmpty();
    }
}

public sealed class EnrollmentService(
    IResultGenDbContext db, ITenantContext tenant, IValidator<EnrollStudentRequest> validator)
{
    public async Task<IReadOnlyList<EnrollmentDto>> ListAsync(Guid? academicSessionId, Guid? schoolClassId, CancellationToken ct)
    {
        var visible = db.VisibleStudents(tenant);
        var query = db.Enrollments.AsNoTracking().Where(e => visible.Any(s => s.Id == e.StudentId));
        if (academicSessionId is { } sessionId) query = query.Where(e => e.AcademicSessionId == sessionId);
        if (schoolClassId is { } classId) query = query.Where(e => e.SchoolClassId == classId);

        return await query
            .OrderBy(e => e.SchoolClass!.Name).ThenBy(e => e.Student!.LastName).ThenBy(e => e.Student!.FirstName)
            .Select(e => new EnrollmentDto(
                e.Id, e.StudentId, e.Student!.FirstName + " " + e.Student.LastName,
                e.SchoolClassId, e.SchoolClass!.Name, e.AcademicSessionId, e.AcademicSession!.Name))
            .ToListAsync(ct);
    }

    /// <summary>Enrols the student for the session, or moves them to another class if already enrolled.</summary>
    public async Task<EnrollmentDto> EnrollAsync(EnrollStudentRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        await validator.ValidateRequestAsync(request, ct);

        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == request.StudentId, ct)
            ?? throw new NotFoundException(nameof(Student), request.StudentId);
        var schoolClass = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Id == request.SchoolClassId, ct)
            ?? throw new NotFoundException(nameof(SchoolClass), request.SchoolClassId);
        var session = await db.AcademicSessions.FirstOrDefaultAsync(s => s.Id == request.AcademicSessionId, ct)
            ?? throw new NotFoundException(nameof(AcademicSession), request.AcademicSessionId);

        var enrollment = await db.Enrollments.FirstOrDefaultAsync(
            e => e.StudentId == student.Id && e.AcademicSessionId == session.Id, ct);
        if (enrollment is null)
        {
            enrollment = new Enrollment { StudentId = student.Id, SchoolClassId = schoolClass.Id, AcademicSessionId = session.Id };
            db.Enrollments.Add(enrollment);
            db.AuditLogs.Add(AuditLog.Create(tenant, "enrollment.created", nameof(Enrollment), enrollment.Id, request));
        }
        else if (enrollment.SchoolClassId != schoolClass.Id)
        {
            var fromClassId = enrollment.SchoolClassId;
            enrollment.SchoolClassId = schoolClass.Id;
            db.AuditLogs.Add(AuditLog.Create(tenant, "enrollment.moved", nameof(Enrollment), enrollment.Id,
                new { fromClassId, toClassId = schoolClass.Id }));
        }

        await db.SaveChangesAsync(ct);
        return new EnrollmentDto(enrollment.Id, student.Id, $"{student.FirstName} {student.LastName}",
            schoolClass.Id, schoolClass.Name, session.Id, session.Name);
    }
}
