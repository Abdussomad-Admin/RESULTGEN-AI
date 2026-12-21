using System.Text.Json;
using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Audit;

/// <summary>Append-only record of a sensitive action (FR-1.6).</summary>
public sealed class AuditLog : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid? UserId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>JSON (stored as PostgreSQL jsonb). Never contains passwords.</summary>
    public string? Details { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static AuditLog Create(ITenantContext tenant, string action, string entityType, Guid? entityId, object? details = null) =>
        new()
        {
            UserId = tenant.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is null ? null : JsonSerializer.Serialize(details, JsonOptions),
        };
}
