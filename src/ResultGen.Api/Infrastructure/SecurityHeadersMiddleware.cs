namespace ResultGen.Api.Infrastructure;

/// <summary>
/// Adds security headers to every API response, errors included (set in OnStarting, so they are there even when
/// the exception handler writes the body). /api serves only JSON and PDF, so its Content-Security-Policy
/// allows nothing to load or frame it. The Scalar API explorer (Development only) needs scripts and styles,
/// so /scalar keeps a looser policy.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    public const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>For the web app's own files (Docker image): only our own scripts, fonts and API. MUI writes its
    /// styles into the page while it runs, so inline styles have to be allowed; inline scripts are not.</summary>
    public const string WebAppPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self' data:; " +
        "img-src 'self' data: blob:; connect-src 'self'; manifest-src 'self'; " +
        "frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            var isExplorer = environment.IsDevelopment() && context.Request.Path.StartsWithSegments("/scalar");
            if (!isExplorer)
            {
                headers.ContentSecurityPolicy = context.Request.Path.StartsWithSegments("/api") ? ApiPolicy : WebAppPolicy;
            }
            return Task.CompletedTask;
        });
        return next(context);
    }
}
