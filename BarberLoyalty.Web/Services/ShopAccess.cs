using System.Security.Claims;
using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// Who runs which shop and who is a customer where: how a request finds its shop. It is read from
// the database every time, never from the sign-in cookie, so taking access away works at once.
public sealed class ShopAccess(
    ApplicationDbContext db, UserManager<ApplicationUser> users, ICurrentShop currentShop)
{
    // The answer for the person of this request: the page and its menu both ask.
    private (string UserId, int? ShopId)? asAdmin;

    // The shop this signed-in person runs, which becomes the current shop. With more than one,
    // the one with the lowest number. Null when they run none.
    public async Task<int?> UseShopOfAdminAsync(ClaimsPrincipal principal)
    {
        if (users.GetUserId(principal) is not { } userId)
        {
            return null;
        }

        if (asAdmin?.UserId != userId)
        {
            var found = await (
                    from user in db.Users
                    where user.Id == userId && user.EmailConfirmed
                    join admin in db.ShopAdmins on user.NormalizedEmail equals admin.NormalizedEmail
                    orderby admin.ShopId
                    select (int?)admin.ShopId)
                .FirstOrDefaultAsync();
            asAdmin = (userId, found);
        }

        if (asAdmin.Value.ShopId is { } shopId)
        {
            currentShop.Use(shopId);
        }

        return asAdmin.Value.ShopId;
    }

    // The shop whose card this customer sees, which becomes the current shop. With more than
    // one, the one with the lowest number: choosing comes with the list of cards. Null when they
    // have joined none.
    public async Task<int?> UseShopOfCustomerAsync(string customerId, CancellationToken cancellationToken = default)
    {
        // Across shops on purpose: these are the customer's own memberships, and one of them
        // says which shop this request is about.
        var shopId = await db.ShopCustomers.IgnoreQueryFilters()
            .Where(member => member.CustomerId == customerId)
            .OrderBy(member => member.ShopId)
            .Select(member => (int?)member.ShopId)
            .FirstOrDefaultAsync(cancellationToken);

        if (shopId is { } found)
        {
            currentShop.Use(found);
        }

        return shopId;
    }

    // Whether this email address runs a shop, with or without an account.
    public async Task<bool> RunsAShopAsync(string? email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var normalized = users.NormalizeEmail(email.Trim());
        return await db.ShopAdmins.AnyAsync(admin => admin.NormalizedEmail == normalized, cancellationToken);
    }
}
