namespace ResultGen.Core.Common;

/// <summary>The record does not exist for the current user. Records of another school also end up here,
/// so the API never reveals that they exist.</summary>
public sealed class NotFoundException(string entityName, Guid id)
    : Exception($"{entityName} '{id}' was not found.")
{
    public string EntityName { get; } = entityName;
}

/// <summary>The request clashes with existing data, for example a duplicate admission number.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>The signed-in user lacks the permission or scope for this action.</summary>
public sealed class ForbiddenException(string message) : Exception(message);
