using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Identity;

public sealed record MeSchoolDto(Guid Id, string Name);

public sealed record MeDto(
    Guid UserId,
    string Email,
    string FullName,
    MeSchoolDto? School,
    SchoolRole? Role,
    IReadOnlyDictionary<string, PermissionScope> Permissions,
    bool IsPlatformOwner);

public sealed class MeService(IResultGenDbContext db, ITenantContext tenant)
{
    public async Task<MeDto> GetAsync(CancellationToken ct)
    {
        var userId = tenant.RequireUserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(AppUser), userId);

        MeSchoolDto? school = null;
        if (tenant.SchoolId is { } schoolId)
        {
            school = await db.Schools.AsNoTracking()
                .Where(s => s.Id == schoolId)
                .Select(s => new MeSchoolDto(s.Id, s.Name))
                .FirstOrDefaultAsync(ct);
        }

        var permissions = tenant.Role is { } role
            ? RolePermissions.For(role)
            : new Dictionary<string, PermissionScope>();

        return new MeDto(user.Id, user.Email ?? "", user.FullName, school, tenant.Role, permissions, user.IsPlatformAdmin);
    }
}
