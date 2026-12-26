using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Identity;

public sealed record SchoolUserDto(Guid Id, string Email, string FullName, SchoolRole Role, bool IsLockedOut);

public sealed record CreateSchoolUserRequest(string Email, string FullName, SchoolRole Role, string Password);

public sealed record CreateStudentLoginRequest(string Email, string Password);

public sealed class CreateSchoolUserRequestValidator : AbstractValidator<CreateSchoolUserRequest>
{
    public CreateSchoolUserRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Role)
            .Must(r => r is SchoolRole.Teacher or SchoolRole.Parent)
            .WithMessage("Admins can create Teacher and Parent accounts.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(10);
    }
}

/// <summary>
/// Admins create teacher and parent accounts (there is no public sign-up). Teachers need teachers.manage;
/// parents are managed together with students, so they need students.manage.
/// </summary>
public sealed class UserService(
    IResultGenDbContext db,
    ITenantContext tenant,
    UserManager<AppUser> userManager,
    IValidator<CreateSchoolUserRequest> validator,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<SchoolUserDto>> ListAsync(SchoolRole? role, CancellationToken ct)
    {
        tenant.RequireScope(role is SchoolRole.Parent or SchoolRole.Student ? Permissions.StudentsManage : Permissions.TeachersManage);
        var now = clock.GetUtcNow();
        var memberships = db.SchoolMemberships.AsNoTracking();
        // Student logins are managed on the Students page; a large school has thousands of them.
        memberships = role is { } r ? memberships.Where(m => m.Role == r) : memberships.Where(m => m.Role != SchoolRole.Student);

        return await memberships
            .OrderBy(m => m.Role).ThenBy(m => m.User!.FullName)
            .Select(m => new SchoolUserDto(
                m.UserId, m.User!.Email ?? "", m.User.FullName, m.Role,
                m.User.LockoutEnd != null && m.User.LockoutEnd > now))
            .ToListAsync(ct);
    }

    public async Task<SchoolUserDto> CreateAsync(CreateSchoolUserRequest request, CancellationToken ct)
    {
        await validator.ValidateRequestAsync(request, ct);
        tenant.RequireScope(request.Role == SchoolRole.Parent ? Permissions.StudentsManage : Permissions.TeachersManage);

        return await CreateAccountAsync(request.Email.Trim(), request.FullName.Trim(), request.Role, request.Password, null, ct);
    }

    /// <summary>A login for one student. It can be linked to one student record only.</summary>
    public async Task CreateStudentLoginAsync(Guid studentId, CreateStudentLoginRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new NotFoundException(nameof(Student), studentId);
        if (student.UserId is not null) throw new ConflictException("This student already has a login.");
        var fullName = $"{student.FirstName} {student.LastName}";
        await validator.ValidateRequestAsync(new CreateSchoolUserRequest(request.Email, fullName, SchoolRole.Parent, request.Password), ct);
        await CreateAccountAsync(request.Email.Trim(), fullName, SchoolRole.Student, request.Password, student, ct);
    }

    /// <summary>Removes a student's login (for example a wrong link). The student record and its scores stay.</summary>
    public async Task RemoveStudentLoginAsync(Guid studentId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new NotFoundException(nameof(Student), studentId);
        var user = student.UserId is { } id ? await userManager.FindByIdAsync(id.ToString()) : null;
        if (user is null) throw new NotFoundException(nameof(AppUser), studentId);

        student.UserId = null;
        db.SchoolMemberships.RemoveRange(await db.SchoolMemberships.Where(m => m.UserId == user.Id && m.Role == SchoolRole.Student).ToListAsync(ct));
        db.AuditLogs.Add(AuditLog.Create(tenant, "student-login.removed", nameof(Student), studentId));
        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded) throw new ConflictException("The login could not be removed. Please try again.");
    }

    private async Task<SchoolUserDto> CreateAccountAsync(string email, string fullName, SchoolRole role, string password, Student? student, CancellationToken ct)
    {
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new AppUser { UserName = email, Email = email, FullName = fullName };
        if (student is not null) student.UserId = user.Id;

        // The membership and audit entry are tracked first, so UserManager's single SaveChanges stores the
        // user, membership and audit row together (all or nothing).
        db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = role });
        db.AuditLogs.Add(AuditLog.Create(tenant, "user.created", nameof(AppUser), user.Id,
            new { email, role = role.ToString() }));

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new ValidationException(result.Errors.Select(e =>
                new FluentValidation.Results.ValidationFailure(
                    e.Code.Contains("Password", StringComparison.Ordinal) ? nameof(CreateSchoolUserRequest.Password) : nameof(CreateSchoolUserRequest.Email),
                    e.Description)));
        }

        return new SchoolUserDto(user.Id, email, user.FullName, role, false);
    }
}
