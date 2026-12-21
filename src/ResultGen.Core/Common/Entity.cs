namespace ResultGen.Core.Common;

/// <summary>Base class for entities. Ids are version 7 GUIDs: unique without a database round trip,
/// and time-ordered so new rows land at the end of the primary key index.</summary>
public abstract class Entity
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
}
