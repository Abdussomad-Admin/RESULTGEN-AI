using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Identity;

public sealed record SchoolUserDto(Guid Id, string Email, string FullName, SchoolRole Role, bool IsLockedOut);

public sealed record CreateSchoolUserRequest(string Email, string FullName, SchoolRole Role, string Password);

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
        tenant.RequireScope(role == SchoolRole.Parent ? Permissions.StudentsManage : Permissions.TeachersManage);
        var now = clock.GetUtcNow();
        var memberships = db.SchoolMemberships.AsNoTracking();
        if (role is { } r) memberships = memberships.Where(m => m.Role == r);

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

        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new AppUser { UserName = email, Email = email, FullName = request.FullName.Trim() };

        // The membership and audit entry are tracked first, so UserManager's single SaveChanges stores the
        // user, membership and audit row together (all or nothing).
        db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = request.Role });
        db.AuditLogs.Add(AuditLog.Create(tenant, "user.created", nameof(AppUser), user.Id,
            new { email, role = request.Role.ToString() }));

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            throw new ValidationException(result.Errors.Select(e =>
                new FluentValidation.Results.ValidationFailure(
                    e.Code.Contains("Password", StringComparison.Ordinal) ? nameof(request.Password) : nameof(request.Email),
                    e.Description)));
        }

        return new SchoolUserDto(user.Id, email, user.FullName, request.Role, false);
    }
}
