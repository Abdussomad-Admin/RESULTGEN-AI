using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Identity;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Infrastructure.Identity;

/// <summary>
/// Creates the one platform owner account from configuration (user-secrets or environment variables), never from the demo
/// data. A wrong setting is logged and skipped: it must not stop the schools from using the app.
/// </summary>
public sealed class PlatformOwnerSetup(UserManager<AppUser> users, IConfiguration configuration, ILogger<PlatformOwnerSetup> logger)
{
    public const string EmailKey = "Platform:OwnerEmail";
    public const string PasswordKey = "Platform:OwnerPassword";

    public async Task RunAsync()
    {
        var (email, password) = (configuration[EmailKey]?.Trim(), configuration[PasswordKey]);
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password)) return;
        if (password == configuration[DevelopmentSeeder.PasswordConfigKey])
        {
            logger.LogError("The platform owner was not created: {Key} must not be the shared demo password.", PasswordKey);
            return;
        }

        if (await users.FindByEmailAsync(email) is { } existing)
        {
            // An existing person is never promoted by a setting: an email typed wrong would give a school user this right.
            if (!existing.IsPlatformAdmin) logger.LogError("The platform owner was not created: the email in {Key} already belongs to another account.", EmailKey);
            return;
        }

        var result = await users.CreateAsync(new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Platform owner", IsPlatformAdmin = true }, password);
        if (result.Succeeded) logger.LogInformation("The platform owner account was created.");
        else logger.LogError("The platform owner was not created: {Errors}", string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
