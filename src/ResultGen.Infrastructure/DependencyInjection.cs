using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResultGen.Core.Common;
using ResultGen.Infrastructure.Persistence;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ResultGen";

    public static IServiceCollection AddResultGenInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<TenantSaveChangesInterceptor>();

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
                options.UseNpgsql(connectionString);
            }

            options.AddInterceptors(sp.GetRequiredService<TenantSaveChangesInterceptor>());
        });
        services.AddScoped<IResultGenDbContext>(sp => sp.GetRequiredService<ResultGenDbContext>());
        services.AddScoped<DevelopmentSeeder>();
        return services;
    }

    public static bool HasDatabaseConnectionString(this IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString(ConnectionStringName));
}
