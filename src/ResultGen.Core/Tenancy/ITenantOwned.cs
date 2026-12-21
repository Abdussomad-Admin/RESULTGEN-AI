namespace ResultGen.Core.Tenancy;

/// <summary>Marks an entity that belongs to exactly one school. Every type implementing this gets an
/// automatic query filter and write guard in the DbContext (ADR-0003).</summary>
public interface ITenantOwned
{
    Guid SchoolId { get; set; }
}
