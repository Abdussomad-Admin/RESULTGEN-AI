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
                if (path.EndsWith("/register", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();

                // The public demo's accounts are shared. Without this, one visitor could change the password or
                // switch on two-factor sign-in and lock everyone else out.
                if (HttpMethods.IsPost(context.HttpContext.Request.Method)
                    && path.Contains("/manage/", StringComparison.OrdinalIgnoreCase)
                    && context.HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue("Demo:SharedAccounts", false))
                {
                    return Results.Problem("The demo accounts are shared, so their sign-in details cannot be changed.", statusCode: 403);
                }

                return await next(context);
            });

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(IdentityConstants.ApplicationScheme);
            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }
}
