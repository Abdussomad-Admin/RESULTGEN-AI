using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Audit;

public sealed record AuditLogDto(
    Guid Id, DateTimeOffset OccurredAt, Guid? UserId, string? UserName, string Action, string EntityType, Guid? EntityId, string? ChangedFields, string? Details);

/// <summary>From and To are whole days in UTC, both included.</summary>
public sealed record AuditFilter(string? EntityType, Guid? UserId, DateOnly? From, DateOnly? To);

public sealed record AuditPersonDto(Guid Id, string Name);

public sealed record AuditOptionsDto(IReadOnlyList<string> EntityTypes, IReadOnlyList<AuditPersonDto> People);

public sealed class AuditService(IResultGenDbContext db, ITenantContext tenant)
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditFilter filter, int? page, int? pageSize, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.AuditView);
        var (p, size) = Paging.Normalise(page, pageSize);
        var logs = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.EntityType)) logs = logs.Where(l => l.EntityType == filter.EntityType);
        if (filter.UserId is { } userId) logs = logs.Where(l => l.UserId == userId);
        if (filter.From is { } from) logs = logs.Where(l => l.OccurredAt >= StartOf(from));
        if (filter.To is { } to && to < DateOnly.MaxValue) logs = logs.Where(l => l.OccurredAt < StartOf(to.AddDays(1)));

        var total = await logs.CountAsync(ct);
        var items = await logs
            .OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(l => new AuditLogDto(
                l.Id, l.OccurredAt, l.UserId,
                db.Users.Where(u => u.Id == l.UserId).Select(u => u.FullName).FirstOrDefault(),
                l.Action, l.EntityType, l.EntityId, l.ChangedFields, l.Details))
            .ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items, p, size, total);
    }

    /// <summary>The kinds of record and the people that appear in this school's log.</summary>
    public async Task<AuditOptionsDto> OptionsAsync(CancellationToken ct)
    {
        tenant.RequireScope(Permissions.AuditView);
        var types = await db.AuditLogs.Select(l => l.EntityType).Distinct().OrderBy(t => t).ToListAsync(ct);
        var ids = await db.AuditLogs.Where(l => l.UserId != null).Select(l => l.UserId!.Value).Distinct().ToListAsync(ct);
        var people = await db.Users.Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => new AuditPersonDto(u.Id, u.FullName)).ToListAsync(ct);
        return new AuditOptionsDto(types, people);
    }

    private static DateTimeOffset StartOf(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
