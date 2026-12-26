using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Platform;

public sealed record CreateSchoolRequest(string Name, string AdminFullName, string AdminEmail);

public sealed record InviteAdminRequest(string FullName, string Email);

/// <summary>The secret is returned once and never stored. The web app puts it behind "#", which browsers do not send to servers.</summary>
public sealed record InviteCreatedDto(Guid SchoolId, string SchoolName, string Email, string Token, DateTimeOffset ExpiresAt);

public sealed record PlatformSchoolDto(Guid Id, string Name, DateTimeOffset CreatedAt, int Students, int Staff, int Admins, DateTimeOffset? OpenInviteUntil);

public sealed record InviteTokenRequest(string Token);

public sealed record InviteInfoDto(string SchoolName, string FullName, string Email, bool IsNewAccount);

public sealed record AcceptInviteRequest(string Token, string Password);

public sealed class CreateSchoolRequestValidator : AbstractValidator<CreateSchoolRequest>
{
    public CreateSchoolRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AdminFullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AdminEmail).NotEmpty().EmailAddress().MaximumLength(256);
    }
}

public sealed class InviteAdminRequestValidator : AbstractValidator<InviteAdminRequest>
{
    public InviteAdminRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
    }
}

/// <summary>
/// What the platform owner can do: create schools and invite their admins. The owner belongs to no school and sees only
/// counts, never a student, a score or a report. Accepting an invite needs no sign-in, only the secret in the link.
/// </summary>
public sealed partial class PlatformService(
    IResultGenDbContext db,
    TenantContext tenant,
    UserManager<AppUser> users,
    IValidator<CreateSchoolRequest> schoolValidator,
    IValidator<InviteAdminRequest> inviteValidator,
    TimeProvider clock)
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromHours(72);
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<PlatformSchoolDto>> ListAsync(CancellationToken ct)
    {
        await RequireOwnerAsync(ct);
        var now = clock.GetUtcNow();
        return await db.Schools.AsNoTracking().OrderBy(s => s.Name).Select(s => new PlatformSchoolDto(
                s.Id, s.Name, s.CreatedAt,
                db.Students.IgnoreQueryFilters().Count(x => x.SchoolId == s.Id),
                db.SchoolMemberships.IgnoreQueryFilters().Count(m => m.SchoolId == s.Id && (m.Role == SchoolRole.SchoolAdmin || m.Role == SchoolRole.Teacher)),
                db.SchoolMemberships.IgnoreQueryFilters().Count(m => m.SchoolId == s.Id && m.Role == SchoolRole.SchoolAdmin),
                db.SchoolInvites.IgnoreQueryFilters().Where(i => i.SchoolId == s.Id && i.UserId == null && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                    .Max(i => (DateTimeOffset?)i.ExpiresAt)))
            .ToListAsync(ct);
    }

    /// <summary>A school with the usual grading (CA 40 + Exam 60, grades A to F), ready for its first admin.</summary>
    public async Task<InviteCreatedDto> CreateSchoolAsync(CreateSchoolRequest request, CancellationToken ct)
    {
        var ownerId = await RequireOwnerAsync(ct);
        await schoolValidator.ValidateRequestAsync(request, ct);
        var name = request.Name.Trim();
        if (await db.Schools.AnyAsync(s => s.Name.ToLower() == name.ToLower(), ct)) throw new ConflictException($"There is already a school named {name}.");
        if (await users.FindByEmailAsync(request.AdminEmail.Trim()) is not null) throw new ConflictException("An account with this email already exists. Use another email for the new school's admin.");

        var baseSlug = NotLetterOrDigit().Replace(name.ToLowerInvariant(), "-").Trim('-');
        baseSlug = baseSlug.Length == 0 ? "school" : baseSlug[..Math.Min(baseSlug.Length, 80)];
        var slug = baseSlug;
        for (var n = 2; await db.Schools.AnyAsync(s => s.Slug == slug, ct); n++) slug = $"{baseSlug}-{n}";

        var school = new School { Name = name, Slug = slug };
        db.Schools.Add(school);
        tenant.Set(school.Id, ownerId, null); // the new rows belong to the new school
        db.AssessmentComponents.AddRange(
            new AssessmentComponent { Code = "CA", Name = "Continuous Assessment", MaxScore = 40, Order = 0 },
            new AssessmentComponent { Code = "EXAM", Name = "Examination", MaxScore = 60, Order = 1 });
        var scheme = new GradingScheme { Name = "Standard grades", IsDefault = true };
        db.GradingSchemes.Add(scheme);
        db.GradeBands.AddRange(GradingService.DefaultBands.Select(b => new GradeBand { GradingSchemeId = scheme.Id, MinScore = b.MinScore, Grade = b.Grade, Remark = b.Remark }));
        db.AuditLogs.Add(AuditLog.Create(tenant, "school.created", nameof(School), school.Id));
        var invite = AddInvite(school, request.AdminFullName, request.AdminEmail, ownerId);
        await db.SaveChangesAsync(ct);
        return invite;
    }

    /// <summary>A new link for a new admin, or for an existing admin of this school who forgot the password. Earlier links for
    /// the same email stop working.</summary>
    public async Task<InviteCreatedDto> InviteAsync(Guid schoolId, InviteAdminRequest request, CancellationToken ct)
    {
        var ownerId = await RequireOwnerAsync(ct);
        await inviteValidator.ValidateRequestAsync(request, ct);
        var school = await db.Schools.FirstOrDefaultAsync(s => s.Id == schoolId, ct) ?? throw new NotFoundException(nameof(School), schoolId);
        tenant.Set(school.Id, ownerId, null);
        if (await users.FindByEmailAsync(request.Email.Trim()) is { } existing && !await IsAdminHereAsync(existing.Id, ct))
            throw new ConflictException("This email already belongs to another account, so it cannot become this school's admin.");

        await RevokeOpenAsync(request.Email, ct);
        var invite = AddInvite(school, request.FullName, request.Email, ownerId);
        await db.SaveChangesAsync(ct);
        return invite;
    }

    /// <summary>For a school admin: a link with which one teacher, parent or student of this school sets a new password. The admin
    /// never learns the password. Another admin's password is reset by the platform owner, so admins cannot take over each other.</summary>
    public async Task<InviteCreatedDto> CreateResetLinkAsync(Guid userId, CancellationToken ct)
    {
        if (tenant.Role != SchoolRole.SchoolAdmin) throw new ForbiddenException("Only a school admin can create a password link.");
        var adminId = tenant.RequireUserId();
        var membership = await db.SchoolMemberships.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == userId, ct) ?? throw new NotFoundException(nameof(AppUser), userId);
        tenant.RequireScope(membership.Role is SchoolRole.Teacher ? Permissions.TeachersManage : Permissions.StudentsManage);
        if (!await CanResetAsync(membership.User!, membership.Role, ct))
            throw new ConflictException("This account cannot be reset here. For an admin, ask the platform owner for a new link.");

        var user = membership.User!;
        var school = await db.Schools.FirstAsync(s => s.Id == membership.SchoolId, ct);
        await RevokeOpenAsync(user.Email!, ct);
        var link = AddInvite(school, user.FullName, user.Email!, adminId, user.Id);
        await db.SaveChangesAsync(ct);
        return link;
    }

    /// <summary>The same, starting from the student record.</summary>
    public async Task<InviteCreatedDto> CreateStudentResetLinkAsync(Guid studentId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new NotFoundException(nameof(Students.Student), studentId);
        return await CreateResetLinkAsync(student.UserId ?? throw new ConflictException("This student has no login yet. Create one first."), ct);
    }

    public async Task<InviteInfoDto> GetInviteAsync(InviteTokenRequest request, CancellationToken ct)
    {
        var invite = await OpenInviteAsync(request.Token, ct);
        return new InviteInfoDto(invite.School!.Name, invite.FullName, invite.Email, await users.FindByEmailAsync(invite.Email) is null);
    }

    /// <summary>Creates the admin account with the chosen password, or sets a new password for an existing admin.</summary>
    public async Task AcceptAsync(AcceptInviteRequest request, CancellationToken ct)
    {
        var invite = await OpenInviteAsync(request.Token, ct);
        var isReset = invite.UserId is not null;
        var user = isReset ? await users.FindByIdAsync(invite.UserId.ToString()!) : await users.FindByEmailAsync(invite.Email);
        tenant.Set(invite.SchoolId, user?.Id, null);
        if (isReset)
        {
            // Checked again: since the link was made, the login may be gone or the person may have become an admin.
            var role = user is null ? null : await db.SchoolMemberships.Where(m => m.UserId == user.Id).Select(m => (SchoolRole?)m.Role).FirstOrDefaultAsync(ct);
            if (role is null || !await CanResetAsync(user!, role.Value, ct)) throw new ConflictException("This link is not valid any more. Ask for a new one.");
        }
        else if (user is not null && !await IsAdminHereAsync(user.Id, ct)) throw new ConflictException("This email already belongs to another account.");

        // UsedAt is tracked first, so the account and the used link are stored in the same SaveChanges: both or neither.
        invite.UsedAt = clock.GetUtcNow();
        IdentityResult result;
        try
        {
            if (user is null)
            {
                user = new AppUser { UserName = invite.Email, Email = invite.Email, FullName = invite.FullName };
                db.SchoolMemberships.Add(new SchoolMembership { UserId = user.Id, Role = SchoolRole.SchoolAdmin });
                db.AuditLogs.Add(AuditLog.Create(tenant, "admin-invite.accepted", nameof(AppUser), user.Id));
                result = await users.CreateAsync(user, request.Password ?? "");
            }
            else
            {
                db.AuditLogs.Add(AuditLog.Create(tenant, isReset ? "password.reset" : "admin-password.reset", nameof(AppUser), user.Id));
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                result = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), request.Password ?? "");
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This link has just been used.");
        }

        if (result.Succeeded) return;
        if (result.Errors.All(e => !e.Code.StartsWith("Password", StringComparison.Ordinal))) throw new ConflictException("This link could not be used. Ask for a new one.");
        throw new ValidationException(result.Errors.Select(e => new ValidationFailure(nameof(AcceptInviteRequest.Password), e.Description)));
    }

    private Task<bool> IsAdminHereAsync(Guid userId, CancellationToken ct) =>
        db.SchoolMemberships.AnyAsync(m => m.UserId == userId && m.Role == SchoolRole.SchoolAdmin, ct);

    /// <summary>Only people whose one account belongs to this school alone, and never someone with more rights than a teacher.</summary>
    private async Task<bool> CanResetAsync(AppUser user, SchoolRole role, CancellationToken ct) =>
        role != SchoolRole.SchoolAdmin && !user.IsPlatformAdmin
        && await db.SchoolMemberships.IgnoreQueryFilters().CountAsync(m => m.UserId == user.Id, ct) == 1;

    private async Task RevokeOpenAsync(string address, CancellationToken ct)
    {
        var email = address.Trim().ToLower();
        var now = clock.GetUtcNow();
        foreach (var old in await db.SchoolInvites.Where(i => i.Email.ToLower() == email && i.UsedAt == null && i.RevokedAt == null).ToListAsync(ct)) old.RevokedAt = now;
    }

    private InviteCreatedDto AddInvite(School school, string fullName, string email, Guid createdBy, Guid? resetUserId = null)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = clock.GetUtcNow();
        var invite = new SchoolInvite
        {
            Email = email.Trim(), FullName = fullName.Trim(), TokenHash = Hash(token), CreatedAt = now, CreatedByUserId = createdBy,
            ExpiresAt = now + (resetUserId is null ? InviteLifetime : ResetLifetime), UserId = resetUserId,
        };
        db.SchoolInvites.Add(invite);
        db.AuditLogs.Add(resetUserId is { } id
            ? AuditLog.Create(tenant, "password-link.created", nameof(AppUser), id)
            : AuditLog.Create(tenant, "admin-invite.created", nameof(SchoolInvite), invite.Id));
        return new InviteCreatedDto(school.Id, school.Name, invite.Email, token, invite.ExpiresAt);
    }

    /// <summary>The same message for an unknown, used, replaced or expired link, so nothing can be learned by trying.</summary>
    private async Task<SchoolInvite> OpenInviteAsync(string? token, CancellationToken ct)
    {
        var hash = Hash(token ?? "");
        // Nobody is signed in and the school is not known yet: the secret itself finds the row, so the school filter is skipped here.
        var invite = await db.SchoolInvites.IgnoreQueryFilters().Include(i => i.School).FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        return invite is not null && invite.IsOpen(clock.GetUtcNow())
            ? invite
            : throw new ConflictException("This link is not valid any more. Links work once and for a limited time. Ask for a new one.");
    }

    /// <summary>Checked in the database on every call, so the right ends at once when it is taken away.</summary>
    private async Task<Guid> RequireOwnerAsync(CancellationToken ct)
    {
        var userId = tenant.RequireUserId();
        var tomorrow = clock.GetUtcNow().AddDays(1); // locked for good at start-up, not for 15 minutes after wrong passwords
        return await db.Users.AnyAsync(u => u.Id == userId && u.IsPlatformAdmin && (u.LockoutEnd == null || u.LockoutEnd < tomorrow), ct) ? userId : throw new ForbiddenException("Only the platform owner can do this.");
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotLetterOrDigit();
}
