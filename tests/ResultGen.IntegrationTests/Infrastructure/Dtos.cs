namespace ResultGen.IntegrationTests.Infrastructure;

// Minimal copies of the API's response shapes, so tests check the JSON contract rather than share types.
public sealed record PagedBody<T>(List<T> Items, int Page, int PageSize, int TotalCount);

public sealed record ClassRefBody(Guid Id, string Name);

public sealed record StudentBody(
    Guid Id, string AdmissionNumber, string FirstName, string LastName, string Gender, string PseudonymCode, ClassRefBody? CurrentClass);

public sealed record UserBody(Guid Id, string Email, string FullName, string Role);

public sealed record NamedBody(Guid Id, string Name);

public sealed record MeBody(Guid UserId, string Email, NamedBody? School, string? Role, Dictionary<string, string> Permissions);
