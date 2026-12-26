using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ResultGen.Core.Ai;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Identity;
using ResultGen.Core.Interventions;
using ResultGen.Core.Results;
using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.Infrastructure.Persistence;

/// <summary>
/// Runs just before SaveChanges and makes sure a person's change to an important record is in the audit log, even if the
/// service forgot it. It stores the names of the changed fields, never their values: no scores, names or notes.
/// When the service already added an entry for the same record, the field names are added to that entry instead.
/// The entry is saved in the same transaction as the change. Changes without a person (seed data) are skipped.
/// </summary>
public sealed class AuditSaveChangesInterceptor(ITenantContext tenant) : SaveChangesInterceptor
{
    /// <summary>More changes than this to one kind of record in one save become a single entry with a count.</summary>
    private const int GroupAbove = 20;

    private static readonly HashSet<Type> Audited =
    [
        typeof(SectionScore), typeof(StudentAnswer), typeof(Assessment), typeof(ResultSheet), typeof(Student), typeof(AppUser), typeof(SchoolMembership),
        typeof(AIRecommendation), typeof(ParentReport), typeof(LearningPath), typeof(Intervention), typeof(ParentStudentLink),
    ];

    /// <summary>Changed by every save or by signing in; they say nothing about what a person did.</summary>
    private static readonly HashSet<string> Ignored =
    [
        "Id", "SchoolId", "CreatedAt", "UpdatedAt", "UpdatedByUserId", "ConcurrencyStamp", "SecurityStamp", "AccessFailedCount", "LockoutEnd",
        "NormalizedEmail", "NormalizedUserName",
    ];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? context)
    {
        if (context is null || tenant.SchoolId is null || tenant.UserId is null) return;
        var written = context.ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
        var changes = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => Audited.Contains(e.Metadata.ClrType))
            .Select(e => new Change(e.Metadata.ClrType, e.State, IdOf(e), e.State == EntityState.Modified ? FieldsOf(e) : []))
            .Where(c => c.State != EntityState.Modified || c.Fields.Count > 0)
            .ToList();

        foreach (var group in changes.GroupBy(c => (c.Type, c.State)))
        {
            var isScore = group.Key.Type == typeof(SectionScore) || group.Key.Type == typeof(StudentAnswer);
            if (isScore && written.Any(w => w.Action.StartsWith("scores.", StringComparison.Ordinal))) continue;

            var open = new List<Change>();
            foreach (var change in group)
            {
                var own = written.FirstOrDefault(w => w.EntityId == change.Id && change.Id != Guid.Empty)
                    ?? written.FirstOrDefault(w => w.EntityId is null && w.EntityType == change.Type.Name);
                if (own is null) open.Add(change);
                else if (change.Fields.Count > 0) own.AddChangedFields(change.Fields);
            }

            var action = $"{group.Key.Type.Name.ToLowerInvariant()}.{(group.Key.State switch { EntityState.Added => "added", EntityState.Deleted => "removed", _ => "changed" })}";
            if (open.Count > (isScore ? 0 : GroupAbove))
            {
                var entry = AuditLog.Create(tenant, action, group.Key.Type.Name, null, new { count = open.Count });
                entry.AddChangedFields(open.SelectMany(c => c.Fields));
                context.Add(entry);
                continue;
            }

            foreach (var change in open)
            {
                var entry = AuditLog.Create(tenant, action, group.Key.Type.Name, change.Id);
                entry.AddChangedFields(change.Fields);
                context.Add(entry);
            }
        }
    }

    private sealed record Change(Type Type, EntityState State, Guid Id, IReadOnlyList<string> Fields);

    /// <summary>A membership is about its user, so both changes are one entry.</summary>
    private static Guid IdOf(EntityEntry entry) => entry.Entity is SchoolMembership membership ? membership.UserId : (Guid)entry.Property("Id").CurrentValue!;

    private static List<string> FieldsOf(EntityEntry entry) => entry.Properties
        .Where(p => p.IsModified && !Ignored.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue))
        .Select(p => p.Metadata.Name == "PasswordHash" ? "Password" : p.Metadata.Name).ToList();
}
