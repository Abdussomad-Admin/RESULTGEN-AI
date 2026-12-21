using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ResultGen.Core.Identity;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Identity;

/// <summary>
/// Builds the claims stored in the sign-in cookie. Adds the user's school and role so every later request
/// knows its tenant without trusting anything the browser sends.
/// A user with several memberships gets the oldest one for now; choosing a school is later work.
/// </summary>
public sealed class ResultGenClaimsPrincipalFactory(
    UserManager<AppUser> userManager,
    IOptions<IdentityOptions> options,
    ResultGenDbContext db)
    : UserClaimsPrincipalFactory<AppUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(ResultGenClaimTypes.FullName, user.FullName));

        if (user.IsPlatformAdmin)
        {
            identity.AddClaim(new Claim(ResultGenClaimTypes.PlatformAdmin, "true"));
        }

        // Signing in happens before there is a tenant, so this one query deliberately skips the school filter.
        var membership = await db.SchoolMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.UserId == user.Id)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .FirstOrDefaultAsync();

        if (membership is not null)
        {
            identity.AddClaim(new Claim(ResultGenClaimTypes.SchoolId, membership.SchoolId.ToString()));
            identity.AddClaim(new Claim(ResultGenClaimTypes.Role, membership.Role.ToString()));
        }

        return identity;
    }
}
