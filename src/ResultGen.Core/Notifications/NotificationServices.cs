using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Notifications;

public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Message, string Link, DateTimeOffset CreatedAt, bool IsRead);

public sealed record UnreadCountDto(int Count);

/// <summary>What a notification says. For a student, Child is null; for a parent it is the child's first name.</summary>
public delegate (string Title, string Message, string Link) NotificationText(string? child, Guid studentId);

/// <summary>Adds notifications to the current SaveChanges, so they are stored together with the event they are about, or not at all.</summary>
public sealed class NotificationWriter(IResultGenDbContext db, TimeProvider clock)
{
    /// <summary>One for each student with a login and one for each linked parent, only about that student. People who already have
    /// one about the same source are skipped.</summary>
    internal async Task AddForStudentsAsync(
        NotificationType type, Guid sourceId, IReadOnlyCollection<Guid> studentIds, NotificationText text, CancellationToken ct, bool parentsOnly = false)
    {
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).Select(s => new { s.Id, s.FirstName, s.UserId }).ToListAsync(ct);
        var parents = (await db.ParentStudentLinks.AsNoTracking().Where(l => studentIds.Contains(l.StudentId)).Select(l => new { l.StudentId, l.ParentUserId }).ToListAsync(ct))
            .ToLookup(l => l.StudentId, l => l.ParentUserId);
        var told = (await db.Notifications.AsNoTracking().Where(n => n.SourceId == sourceId).Select(n => new { n.RecipientUserId, n.StudentId }).ToListAsync(ct))
            .Select(n => (n.RecipientUserId, n.StudentId)).ToHashSet();

        foreach (var student in students)
        {
            if (!parentsOnly && student.UserId is { } userId) Add(userId, null);
            foreach (var parent in parents[student.Id]) Add(parent, student.FirstName);

            void Add(Guid recipient, string? child)
            {
                if (!told.Add((recipient, student.Id))) return;
                var (title, message, link) = text(child, student.Id);
                db.Notifications.Add(New(type, sourceId, recipient, title, message, link, student.Id));
            }
        }
    }

    internal void Add(NotificationType type, Guid sourceId, Guid recipient, string title, string message, string link) =>
        db.Notifications.Add(New(type, sourceId, recipient, title, message, link, null));

    /// <summary>When a result is taken back, its notifications go too: their link would lead nowhere. A new release tells everyone again.</summary>
    internal async Task RemoveAsync(Guid sourceId, CancellationToken ct) =>
        db.Notifications.RemoveRange(await db.Notifications.Where(n => n.SourceId == sourceId).ToListAsync(ct));

    private Notification New(NotificationType type, Guid sourceId, Guid recipient, string title, string message, string link, Guid? studentId) => new()
    {
        Type = type, SourceId = sourceId, RecipientUserId = recipient, StudentId = studentId, Link = link, CreatedAt = clock.GetUtcNow(),
        Title = title.Length > 200 ? title[..200] : title, Message = message,
    };
}

/// <summary>The signed-in person's own notifications. Nobody, not even an admin, can read another person's.</summary>
public sealed class NotificationService(IResultGenDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<PagedResult<NotificationDto>> ListAsync(int? page, int? pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalise(page, pageSize);
        var items = await Mine().AsNoTracking().OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip((p - 1) * size).Take(size)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Message, n.Link, n.CreatedAt, n.ReadAt != null)).ToListAsync(ct);
        return new PagedResult<NotificationDto>(items, p, size, await Mine().CountAsync(ct));
    }

    public async Task<UnreadCountDto> UnreadCountAsync(CancellationToken ct) => new(await Mine().CountAsync(n => n.ReadAt == null, ct));

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var notification = await Mine().FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw new NotFoundException(nameof(Notification), id);
        notification.ReadAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    public Task MarkAllReadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return Mine().Where(n => n.ReadAt == null).ExecuteUpdateAsync(u => u.SetProperty(n => n.ReadAt, now), ct);
    }

    private IQueryable<Notification> Mine()
    {
        var userId = tenant.RequireUserId();
        return db.Notifications.Where(n => n.RecipientUserId == userId);
    }
}
