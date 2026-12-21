using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public sealed record ParentLinkDto(
    Guid Id, Guid ParentUserId, string ParentName, string ParentEmail, Guid StudentId, string StudentName, string AdmissionNumber);

public sealed record CreateParentLinkRequest(Guid ParentUserId, Guid StudentId);

public sealed class CreateParentLinkRequestValidator : AbstractValidator<CreateParentLinkRequest>
{
    public CreateParentLinkRequestValidator()
    {
        RuleFor(x => x.ParentUserId).NotEmpty();
        RuleFor(x => x.StudentId).NotEmpty();
    }
}

/// <summary>Parent links are managed with students (students.manage), as admins do in FR-2.5.</summary>
public sealed class ParentLinkService(
    IResultGenDbContext db, ITenantContext tenant, IValidator<CreateParentLinkRequest> validator)
{
    public async Task<IReadOnlyList<ParentLinkDto>> ListAsync(Guid? studentId, Guid? parentUserId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var query = db.ParentStudentLinks.AsNoTracking();
        if (studentId is { } sid) query = query.Where(l => l.StudentId == sid);
        if (parentUserId is { } pid) query = query.Where(l => l.ParentUserId == pid);

        return await query
            .OrderBy(l => l.Parent!.FullName).ThenBy(l => l.Student!.LastName)
            .Select(l => new ParentLinkDto(
                l.Id, l.ParentUserId, l.Parent!.FullName, l.Parent.Email ?? "",
                l.StudentId, l.Student!.FirstName + " " + l.Student.LastName, l.Student.AdmissionNumber))
            .ToListAsync(ct);
    }

    public async Task<ParentLinkDto> CreateAsync(CreateParentLinkRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        await validator.ValidateRequestAsync(request, ct);

        // Both sides are loaded through the school filter, so a parent or student of another school is a 404.
        var parent = await db.SchoolMemberships
            .Where(m => m.UserId == request.ParentUserId && m.Role == SchoolRole.Parent)
            .Select(m => m.User!)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Parent", request.ParentUserId);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == request.StudentId, ct)
            ?? throw new NotFoundException(nameof(Student), request.StudentId);

        if (await db.ParentStudentLinks.AnyAsync(l => l.ParentUserId == parent.Id && l.StudentId == student.Id, ct))
        {
            throw new ConflictException("This parent is already linked to that student.");
        }

        var link = new ParentStudentLink { ParentUserId = parent.Id, StudentId = student.Id };
        db.ParentStudentLinks.Add(link);
        db.AuditLogs.Add(AuditLog.Create(tenant, "parent-link.created", nameof(ParentStudentLink), link.Id, request));
        await db.SaveChangesAsync(ct);

        return new ParentLinkDto(link.Id, parent.Id, parent.FullName, parent.Email ?? "",
            student.Id, $"{student.FirstName} {student.LastName}", student.AdmissionNumber);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var link = await db.ParentStudentLinks.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new NotFoundException(nameof(ParentStudentLink), id);
        db.ParentStudentLinks.Remove(link);
        db.AuditLogs.Add(AuditLog.Create(tenant, "parent-link.deleted", nameof(ParentStudentLink), id));
        await db.SaveChangesAsync(ct);
    }
}
