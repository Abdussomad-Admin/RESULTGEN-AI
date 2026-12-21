using FluentValidation;

namespace ResultGen.Core.Common;

public static class ValidationExtensions
{
    /// <summary>Validates and throws FluentValidation's ValidationException, which the API turns into a 400.</summary>
    public static Task ValidateRequestAsync<T>(this IValidator<T> validator, T request, CancellationToken ct) =>
        validator.ValidateAndThrowAsync(request, ct);
}
