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

/// <summary>A feature needs configuration that is missing, e.g. AI without an API key. Maps to 503.</summary>
public sealed class ServiceUnavailableException(string message) : Exception(message);

/// <summary>Too many requests in a short time, e.g. the per-school AI limit. Maps to 429.</summary>
public sealed class TooManyRequestsException(string message) : Exception(message);

/// <summary>An external service (the AI model) failed or replied unusably. Maps to 502.</summary>
public sealed class UpstreamFailedException(string message) : Exception(message);
