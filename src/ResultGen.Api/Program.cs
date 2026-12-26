using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using ResultGen.Api.Authorization;
using ResultGen.Api.Infrastructure;
using ResultGen.Core;
using ResultGen.Core.Identity;
using ResultGen.Infrastructure;
using ResultGen.Infrastructure.Identity;
using ResultGen.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddResultGenHosting();

builder.Services.AddResultGenCore();
builder.Services.AddResultGenInfrastructure();
builder.Services.AddHostedService<ResultGen.Api.Infrastructure.AiJobWorker>();

// ---- Identity: password hashing, lockout, cookie sign-in (ADR-0004) ----
builder.Services
    .AddIdentityApiEndpoints<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 10;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<ResultGenDbContext>()
    .AddClaimsPrincipalFactory<ResultGenClaimsPrincipalFactory>();

// A changed or reset password ends the sessions opened with the old one within 5 minutes (the default is 30).
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "rg.auth";
    options.Cookie.HttpOnly = true;                          // JavaScript cannot read it
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // only sent over HTTPS (browsers treat localhost as secure)
    options.Cookie.SameSite = SameSiteMode.Strict;            // never sent on cross-site requests (CSRF protection)
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;

    // An API answers 401/403; it must not redirect to an HTML login page.
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// ---- Authorisation: permissions, not role names ----
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.SchoolMember, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(ResultGenClaimTypes.SchoolId))
    .AddPolicy(Policies.PlatformOwner, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(ResultGenClaimTypes.PlatformAdmin));

// ---- Rate limiting: /api/auth per address (slows password guessing), AI requests per person (protects the quota) ----
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimitPolicy, httpContext =>
    {
        var permitLimit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:AuthPermitLimit", 10);
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
    });
    options.AddPolicy(RateLimitPolicies.Ai, httpContext =>
    {
        var permitLimit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:AiPermitLimit", 10);
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
    });
});

// ---- MVC, errors and OpenAPI ----
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseResultGenReverseProxy();

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // OpenAPI JSON at /openapi/v1.json and the Scalar API explorer at /scalar.
    app.MapOpenApi();
    app.MapScalarApiReference();
}

await app.PrepareDatabaseAsync();

// In Development the browser reaches the API through the Vite proxy over plain http. Redirecting
// those calls to https://localhost:7018 would send the browser to another origin, where the request
// fails ("Failed to fetch"). Outside Development every request is redirected to HTTPS as usual.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseResultGenWebApp();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantContextMiddleware>();
app.UseRateLimiter();

app.MapResultGenAuth();
app.MapControllers();
app.MapResultGenWebApp();

app.Run();

// Makes the compiler-generated Program class visible to WebApplicationFactory<Program> in integration tests.
public partial class Program { }
