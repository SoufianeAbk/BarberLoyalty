using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BarberLoyalty.Web.Services;

// The two kinds of admin. Both are looked up on every request: nothing in the sign-in cookie
// says that someone is one, so taking it away works at once.
public static class Policies
{
    // Runs the platform: the address in the Admin:Email setting.
    public const string PlatformAdmin = nameof(PlatformAdmin);

    // Runs a shop. Passing this also makes that shop the current one.
    public const string ShopAdmin = nameof(ShopAdmin);
}

public sealed class PlatformAdminRequirement : IAuthorizationRequirement;

public sealed class ShopAdminRequirement : IAuthorizationRequirement;

public sealed class PlatformAdminHandler(UserManager<ApplicationUser> users, PlatformAdminAccount platformAdmin)
    : AuthorizationHandler<PlatformAdminRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PlatformAdminRequirement requirement)
    {
        if (await users.GetUserAsync(context.User) is { EmailConfirmed: true } user
            && platformAdmin.Matches(user.Email))
        {
            context.Succeed(requirement);
        }
    }
}

public sealed class ShopAdminHandler(ShopAccess shops) : AuthorizationHandler<ShopAdminRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ShopAdminRequirement requirement)
    {
        if (await shops.UseShopOfAdminAsync(context.User) is not null)
        {
            context.Succeed(requirement);
        }
    }
}
