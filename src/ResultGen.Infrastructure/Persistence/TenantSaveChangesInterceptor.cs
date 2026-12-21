using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ResultGen.Core.Tenancy;

namespace ResultGen.Infrastructure.Persistence;

/// <summary>
/// Runs just before SaveChanges. Stamps SchoolId on new school-owned entities and refuses to save any
/// entity that belongs to a different school than the current one (ADR-0003).
/// </summary>
public sealed class TenantSaveChangesInterceptor(ITenantContext tenant) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Guard(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Guard(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Guard(DbContext? context)
    {
        if (context is null) return;

        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            var kind = entry.State switch
            {
                EntityState.Added => TenantWriteKind.Added,
                EntityState.Modified => TenantWriteKind.Modified,
                EntityState.Deleted => TenantWriteKind.Deleted,
                _ => (TenantWriteKind?)null,
            };
            if (kind is null) continue;

            Guid? original = kind == TenantWriteKind.Added
                ? null
                : entry.OriginalValues.GetValue<Guid>(nameof(ITenantOwned.SchoolId));

            TenantWriteGuard.Apply(entry.Entity, kind.Value, original, tenant.SchoolId);
        }
    }
}
