using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Api.Infrastructure;

/// <summary>What the app needs when it runs in a container behind a hosting provider's proxy (ADR-0014).</summary>
public static class HostingSetup
{
    public static WebApplicationBuilder AddResultGenHosting(this WebApplicationBuilder builder)
    {
        // Render (and most container hosts) say which port to listen on.
        if (builder.Configuration["PORT"] is { Length: > 0 } port && !builder.Environment.IsDevelopment())
        {
            builder.WebHost.UseUrls($"http://+:{port}");
        }

        // The keys that protect the sign-in cookie. A container's disk is wiped on every restart, which would sign
        // everyone out, so outside Development and tests they live in the database.
        var dataProtection = builder.Services.AddDataProtection().SetApplicationName("ResultGenAI");
        if (builder.Environment.IsProduction()) dataProtection.PersistKeysToDbContext<ResultGenDbContext>();

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Clients can add their own X-Forwarded-For entries. A header that the proxy always overwrites
            // (Cloudflare's CF-Connecting-IP in front of Render) cannot be faked that way.
            if (builder.Configuration["ReverseProxy:ClientIpHeader"] is { Length: > 0 } header)
            {
                options.ForwardedForHeaderName = header;
            }
            options.ForwardLimit = 1;
            // The proxy's address is not fixed. Only turn ReverseProxy:Enabled on where the app cannot be reached
            // except through the proxy.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });
        return builder;
    }

    /// <summary>Must run before anything that looks at the scheme or the client's address.</summary>
    public static void UseResultGenReverseProxy(this WebApplication app)
    {
        if (app.Configuration.GetValue("ReverseProxy:Enabled", false)) app.UseForwardedHeaders();
    }

    private static bool HasWebApp(this WebApplication app) =>
        app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists;

    /// <summary>Serves the built web app from wwwroot, when there is one (the Docker image). In development Vite
    /// serves it instead.</summary>
    public static void UseResultGenWebApp(this WebApplication app)
    {
        if (app.HasWebApp()) app.UseStaticFiles(StaticFiles);
    }

    /// <summary>Any other address opens the web app, which does its own page routing. An unknown /api address
    /// stays a 404: it must never answer with a web page.</summary>
    public static void MapResultGenWebApp(this WebApplication app)
    {
        if (!app.HasWebApp()) return;
        app.MapFallback("/api/{**path}", () => Results.NotFound());
        app.MapFallbackToFile("index.html", StaticFiles);
    }

    private static readonly StaticFileOptions StaticFiles = new()
    {
        OnPrepareResponse = context =>
        {
            // Vite puts a content hash in the names under /assets, so those never change. index.html must be
            // checked each time, or browsers would keep an old version after a deployment.
            context.Context.Response.Headers.CacheControl = context.Context.Request.Path.StartsWithSegments("/assets")
                ? "public, max-age=31536000, immutable"
                : "no-cache";
        },
    };
}
