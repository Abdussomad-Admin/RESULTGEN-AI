using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Academic;

public sealed record TeacherAssignmentDto(
    Guid Id,
    Guid TeacherUserId,
    string TeacherName,
    Guid SchoolClassId,
    string ClassName,
    Guid SubjectId,
    string SubjectName,
    Guid AcademicSessionId,
    string SessionName);

public sealed record CreateTeacherAssignmentRequest(
    Guid TeacherUserId, Guid SchoolClassId, Guid SubjectId, Guid AcademicSessionId);

public sealed class CreateTeacherAssignmentRequestValidator : AbstractValidator<CreateTeacherAssignmentRequest>
{
    public CreateTeacherAssignmentRequestValidator()
    {
        RuleFor(x => x.TeacherUserId).NotEmpty();
        RuleFor(x => x.SchoolClassId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.AcademicSessionId).NotEmpty();
    }
}

public sealed class TeacherAssignmentService(
    IResultGenDbContext db, ITenantContext tenant, IValidator<CreateTeacherAssignmentRequest> validator)
{
    public async Task<IReadOnlyList<TeacherAssignmentDto>> ListAsync(
        Guid? academicSessionId, Guid? teacherUserId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.TeachersManage);
        return await Query(academicSessionId, teacherUserId).ToListAsync(ct);
    }

    /// <summary>The signed-in teacher's own assignments (for "my classes").</summary>
    public async Task<IReadOnlyList<TeacherAssignmentDto>> ListMineAsync(CancellationToken ct)
    {
        var userId = tenant.RequireUserId();
        var currentSessionId = await db.AcademicSessions
            .Where(s => s.IsCurrent).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        return currentSessionId is null
            ? []
            : await Query(currentSessionId, userId).ToListAsync(ct);
    }

    public async Task<TeacherAssignmentDto> CreateAsync(CreateTeacherAssignmentRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.TeachersManage);
        await validator.ValidateRequestAsync(request, ct);

        // Every referenced record is loaded through the school filter: another school's id gives 404.
        var isTeacher = await db.SchoolMemberships.AnyAsync(
            m => m.UserId == request.TeacherUserId && m.Role == SchoolRole.Teacher, ct);
        if (!isTeacher) throw new NotFoundException("Teacher", request.TeacherUserId);
        _ = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Id == request.SchoolClassId, ct)
            ?? throw new NotFoundException(nameof(SchoolClass), request.SchoolClassId);
        _ = await db.Subjects.FirstOrDefaultAsync(s => s.Id == request.SubjectId, ct)
            ?? throw new NotFoundException(nameof(Subject), request.SubjectId);
        _ = await db.AcademicSessions.FirstOrDefaultAsync(s => s.Id == request.AcademicSessionId, ct)
            ?? throw new NotFoundException(nameof(AcademicSession), request.AcademicSessionId);

        var exists = await db.TeacherAssignments.AnyAsync(a =>
            a.TeacherUserId == request.TeacherUserId && a.SchoolClassId == request.SchoolClassId &&
            a.SubjectId == request.SubjectId && a.AcademicSessionId == request.AcademicSessionId, ct);
        if (exists) throw new ConflictException("This teacher is already assigned to that class and subject.");

        var assignment = new TeacherAssignment
        {
            TeacherUserId = request.TeacherUserId,
            SchoolClassId = request.SchoolClassId,
            SubjectId = request.SubjectId,
            AcademicSessionId = request.AcademicSessionId,
        };
        db.TeacherAssignments.Add(assignment);
        db.AuditLogs.Add(AuditLog.Create(tenant, "teacher-assignment.created", nameof(TeacherAssignment), assignment.Id, request));
        await db.SaveChangesAsync(ct);

        return await Query(null, null, assignment.Id).FirstAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.TeachersManage);
        var assignment = await db.TeacherAssignments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException(nameof(TeacherAssignment), id);
        db.TeacherAssignments.Remove(assignment);
        db.AuditLogs.Add(AuditLog.Create(tenant, "teacher-assignment.deleted", nameof(TeacherAssignment), id));
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<TeacherAssignmentDto> Query(Guid? academicSessionId, Guid? teacherUserId, Guid? id = null)
    {
        // Filter here, not on the result: EF Core cannot translate a condition on the finished DTO.
        var query = db.TeacherAssignments.AsNoTracking();
        if (id is { } assignmentId) query = query.Where(a => a.Id == assignmentId);
        if (academicSessionId is { } sessionId) query = query.Where(a => a.AcademicSessionId == sessionId);
        if (teacherUserId is { } teacherId) query = query.Where(a => a.TeacherUserId == teacherId);

        return query
            .OrderBy(a => a.SchoolClass!.Name).ThenBy(a => a.Subject!.Name)
            .Select(a => new TeacherAssignmentDto(
                a.Id,
                a.TeacherUserId,
                a.Teacher!.FullName,
                a.SchoolClassId,
                a.SchoolClass!.Name,
                a.SubjectId,
                a.Subject!.Name,
                a.AcademicSessionId,
                a.AcademicSession!.Name));
    }
}
