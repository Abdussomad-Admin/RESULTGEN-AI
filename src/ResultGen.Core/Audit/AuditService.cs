using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Audit;

public sealed record AuditLogDto(
    Guid Id, DateTimeOffset OccurredAt, Guid? UserId, string? UserName, string Action, string EntityType, Guid? EntityId, string? Details);

public sealed class AuditService(IResultGenDbContext db, ITenantContext tenant)
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(int? page, int? pageSize, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.AuditView);
        var (p, size) = Paging.Normalise(page, pageSize);
        var logs = db.AuditLogs.AsNoTracking();
        var total = await logs.CountAsync(ct);
        var items = await logs
            .OrderByDescending(l => l.OccurredAt)
            .Skip((p - 1) * size).Take(size)
            .Select(l => new AuditLogDto(
                l.Id, l.OccurredAt, l.UserId,
                db.Users.Where(u => u.Id == l.UserId).Select(u => u.FullName).FirstOrDefault(),
                l.Action, l.EntityType, l.EntityId, l.Details))
            .ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items, p, size, total);
    }
}
