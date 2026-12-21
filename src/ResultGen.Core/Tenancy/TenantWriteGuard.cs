namespace ResultGen.Core.Tenancy;

public enum TenantWriteKind
{
    Added,
    Modified,
    Deleted,
}

public sealed class TenantMismatchException(string message) : Exception(message);

/// <summary>
/// The rule applied to every school-owned entity just before it is saved. Kept as a pure function so it
/// can be unit-tested without a database; the EF Core SaveChanges interceptor calls it for each entry.
/// </summary>
public static class TenantWriteGuard
{
    /// <param name="entity">The entity being saved.</param>
    /// <param name="kind">What is happening to it.</param>
    /// <param name="originalSchoolId">For Modified/Deleted: the SchoolId as loaded from the database.</param>
    /// <param name="currentSchoolId">The school of the current user or job.</param>
    public static void Apply(ITenantOwned entity, TenantWriteKind kind, Guid? originalSchoolId, Guid? currentSchoolId)
    {
        if (currentSchoolId is null || currentSchoolId == Guid.Empty)
        {
            throw new TenantMismatchException(
                $"Cannot save {entity.GetType().Name}: there is no current school.");
        }

        if (kind == TenantWriteKind.Added && entity.SchoolId == Guid.Empty)
        {
            entity.SchoolId = currentSchoolId.Value;
            return;
        }

        if (entity.SchoolId != currentSchoolId)
        {
            throw new TenantMismatchException(
                $"Cannot save {entity.GetType().Name}: it belongs to a different school.");
        }

        if (kind != TenantWriteKind.Added && originalSchoolId is not null && originalSchoolId != currentSchoolId)
        {
            throw new TenantMismatchException(
                $"Cannot move {entity.GetType().Name} from another school into the current school.");
        }
    }
}
