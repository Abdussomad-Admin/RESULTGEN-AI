using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Common;
using QuestPDF.Infrastructure;
using ResultGen.Core.Results;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Reports;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ResultGen";

    public static IServiceCollection AddResultGenInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<TenantSaveChangesInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<ResultGen.Infrastructure.Identity.PlatformOwnerSetup>();

        // The connection string is read when the DbContext is created, not at startup, so tests and tools
        // can supply it through configuration after the app is built.
        services.AddDbContext<ResultGenDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                options.UseNpgsql();
            }
            else
            {
                options.UseNpgsql(PostgresConnection.Normalize(connectionString));
            }

            // Audit first: the entries it adds then get their SchoolId from the tenant interceptor.
            options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>(), sp.GetRequiredService<TenantSaveChangesInterceptor>());
        });
        services.AddScoped<IResultGenDbContext>(sp => sp.GetRequiredService<ResultGenDbContext>());
        services.AddScoped<DevelopmentSeeder>();

        // QuestPDF is free under its Community licence for organisations under US$1M annual revenue
        // (ADR-0006). Recheck the licence before any commercial use.
        QuestPDF.Settings.License = LicenseType.Community;
        services.AddSingleton<IReportCardRenderer, QuestPdfReportCardRenderer>();

        // AI model access (ADR-0008). Tests replace this registration with a fake client.
        services.AddSingleton<ResultGen.Core.Ai.IAiModelProvider, ResultGen.Infrastructure.Ai.GeminiModelProvider>();
        return services;
    }

    public static bool HasDatabaseConnectionString(this IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString(ConnectionStringName));
}
