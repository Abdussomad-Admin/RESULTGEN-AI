using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Identity;
using ResultGen.Infrastructure.Seeding;

namespace ResultGen.Infrastructure.Identity;

/// <summary>
/// Runs at start-up. Configuration (user-secrets or environment variables) decides who the platform owner is, never the demo
/// data: the configured account is created, or gets the configured password, and any other owner account is locked.
/// A wrong setting is logged and skipped: it must not stop the schools from using the app.
/// </summary>
public sealed class PlatformOwnerSetup(UserManager<AppUser> users, IConfiguration configuration, ILogger<PlatformOwnerSetup> logger)
{
    public const string EmailKey = "PlatformOwner:Email";
    public const string PasswordKey = "PlatformOwner:Password";

    public async Task RunAsync()
    {
        var (email, password) = (configuration[EmailKey]?.Trim(), configuration[PasswordKey]);
        var normalized = users.NormalizeEmail(string.IsNullOrEmpty(email) ? null : email);
        foreach (var other in await users.Users.Where(u => u.IsPlatformAdmin).ToListAsync())
        {
            if (other.NormalizedEmail == normalized || other.LockoutEnd > DateTimeOffset.UtcNow.AddYears(1)) continue;
            other.LockoutEnabled = true;
            other.LockoutEnd = DateTimeOffset.MaxValue;
            Report(await users.UpdateSecurityStampAsync(other), "locked, because it is not the configured one"); // also ends open sessions
        }

        if (string.IsNullOrEmpty(email)) return;
        if (!string.IsNullOrEmpty(password) && password == configuration[DevelopmentSeeder.PasswordConfigKey])
        {
            logger.LogError("The platform owner was not set up: {Key} must not be the shared demo password.", PasswordKey);
            return;
        }

        if (await users.FindByEmailAsync(email) is { } existing)
        {
            // An existing person is never promoted by a setting: an email typed wrong would give a school user this right.
            if (!existing.IsPlatformAdmin) logger.LogError("The platform owner was not created: the email in {Key} already belongs to another account.", EmailKey);
            else await UpdateAsync(existing, password);
            return;
        }

        if (string.IsNullOrEmpty(password)) return;
        var created = await users.CreateAsync(new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = "Platform owner", IsPlatformAdmin = true }, password);
        Report(created, "created");
    }

    private async Task UpdateAsync(AppUser owner, string? password)
    {
        if (string.IsNullOrEmpty(password)) return;
        if (!await users.CheckPasswordAsync(owner, password))
        {
            var reset = await users.ResetPasswordAsync(owner, await users.GeneratePasswordResetTokenAsync(owner), password);
            Report(reset, "given the configured password");
            if (!reset.Succeeded) return;
        }

        // Locked here earlier, while another email was configured.
        if (owner.LockoutEnd is not null) await users.SetLockoutEndDateAsync(owner, null);
    }

    private void Report(IdentityResult result, string what)
    {
        if (result.Succeeded) logger.LogInformation("The platform owner account was {What}.", what);
        else logger.LogError("The platform owner was not {What}: {Errors}", what, string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
