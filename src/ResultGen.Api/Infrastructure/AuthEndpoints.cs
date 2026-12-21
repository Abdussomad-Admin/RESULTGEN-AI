using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using ResultGen.Core.Identity;

namespace ResultGen.Api.Infrastructure;

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    /// <summary>
    /// Identity's ready-made endpoints under /api/auth (login, manage/info, ...), with public sign-up
    /// switched off and a logout endpoint added. Sign in with POST /api/auth/login?useCookies=true.
    /// </summary>
    public static IEndpointRouteBuilder MapResultGenAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth").RequireRateLimiting(RateLimitPolicy);

        auth.MapIdentityApi<AppUser>()
            .AddEndpointFilter(async (context, next) =>
            {
                // No public sign-up: admins create accounts (POST /api/v1/users).
                var path = context.HttpContext.Request.Path.Value ?? string.Empty;
                return path.EndsWith("/register", StringComparison.OrdinalIgnoreCase)
                    ? Results.NotFound()
                    : await next(context);
            });

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(IdentityConstants.ApplicationScheme);
            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }
}
