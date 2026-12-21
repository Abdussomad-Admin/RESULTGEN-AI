using ResultGen.Core.Identity;

namespace ResultGen.Core.Tenancy;

/// <summary>Who is acting, and for which school, in the current request or job.</summary>
public interface ITenantContext
{
    Guid? SchoolId { get; }
    Guid? UserId { get; }
    SchoolRole? Role { get; }
}

/// <summary>Scoped (one per request). The API fills it from the signed-in user's claims; the seeder and
/// tests set it explicitly. It is never filled from values the browser sends.</summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? SchoolId { get; private set; }
    public Guid? UserId { get; private set; }
    public SchoolRole? Role { get; private set; }

    public void Set(Guid? schoolId, Guid? userId, SchoolRole? role)
    {
        SchoolId = schoolId;
        UserId = userId;
        Role = role;
    }
}
