using System.Security.Claims;
using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// Gives the admin role when someone signs in. It follows the setting instead of the database,
// so changing Admin:Email also takes the role away from the old address.
public sealed class AdminClaimsPrincipalFactory(
    UserManager<ApplicationUser> users, IOptions<IdentityOptions> options, AdminAccount admin)
    : UserClaimsPrincipalFactory<ApplicationUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // Only a proven address counts. Signing in with an emailed code proves it.
        if (user.EmailConfirmed && admin.Matches(user.Email))
        {
            identity.AddClaim(new Claim(Options.ClaimsIdentity.RoleClaimType, AdminAccount.Role));
        }

        return identity;
    }
}
