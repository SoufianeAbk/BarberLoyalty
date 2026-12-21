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

    // The shop this signed-in person runs. With more than one, the one with the lowest number.
    // Null when they run none, and while the platform has switched their shop off.
    public async Task<int?> FindShopOfAdminAsync(ClaimsPrincipal principal)
    {
        if (users.GetUserId(principal) is not { } userId)
        {
            return null;
        }

        if (asAdmin?.UserId != userId)
        {
            var found = await db.ShopsRunBy(userId)
                .Where(shopId => db.Shops.Any(shop => shop.Id == shopId && shop.DisabledAt == null))
                .OrderBy(shopId => shopId)
                .Select(shopId => (int?)shopId)
                .FirstOrDefaultAsync();
            asAdmin = (userId, found);
        }

        return asAdmin.Value.ShopId;
    }

    // The name of the shop this person would run if the platform had not switched it off, so that
    // the app can say why their screens are gone. Null when they run a shop, and when they run none.
    public async Task<string?> FindDisabledShopOfAdminAsync(ClaimsPrincipal principal)
    {
        if (await FindShopOfAdminAsync(principal) is not null || users.GetUserId(principal) is not { } userId)
        {
            return null;
        }

        var run = db.ShopsRunBy(userId);
        return await db.Shops
            .Where(shop => run.Contains(shop.Id) && shop.DisabledAt != null)
            .OrderBy(shop => shop.Id)
            .Select(shop => shop.Name)
            .FirstOrDefaultAsync();
    }

    // The same, and that shop becomes the current one: for the pages that run it.
    public async Task<int?> UseShopOfAdminAsync(ClaimsPrincipal principal)
    {
        var shopId = await FindShopOfAdminAsync(principal);
        if (shopId is { } found)
        {
            currentShop.Use(found);
        }

        return shopId;
    }

    // The name of a shop as it is stored, for the top of the screens of whoever runs it.
    public async Task<string> FindNameAsync(int shopId, CancellationToken cancellationToken = default) =>
        await db.Shops.Where(shop => shop.Id == shopId).Select(shop => shop.Name).FirstOrDefaultAsync(cancellationToken)
        ?? "";

    // Whether the platform has switched this shop off.
    public Task<bool> IsDisabledAsync(int shopId, CancellationToken cancellationToken = default) =>
        db.Shops.AnyAsync(shop => shop.Id == shopId && shop.DisabledAt != null, cancellationToken);

    // The numbers of the shops this account has a card at.
    public async Task<IReadOnlyList<int>> FindCardShopsAsync(
        string userId, CancellationToken cancellationToken = default) =>
        await CardsOf(userId)
            .Select(member => member.ShopId)
            .OrderBy(shopId => shopId)
            .ToListAsync(cancellationToken);

    // The shops this account has a card at, with the contact address each one gave, for the
    // privacy policy.
    public async Task<IReadOnlyList<ShopContact>> FindCardShopContactsAsync(
        string userId, CancellationToken cancellationToken = default)
    {
        var cards = CardsOf(userId);
        return await db.Shops
            .Where(shop => cards.Any(member => member.ShopId == shop.Id))
            .OrderBy(shop => shop.Id)
            .Select(shop => new ShopContact(shop.Name, shop.ContactEmail))
            .ToListAsync(cancellationToken);
    }

    // Makes this the current shop when the account has a card there, and returns it. Null when
    // it has not joined that shop, and when it runs it.
    public async Task<Shop?> UseCardAsync(string userId, int shopId, CancellationToken cancellationToken = default)
    {
        var cards = CardsOf(userId);
        var shop = await db.Shops.AsNoTracking().SingleOrDefaultAsync(
            s => s.Id == shopId && cards.Any(member => member.ShopId == s.Id), cancellationToken);
        if (shop is not null)
        {
            currentShop.Use(shop.Id);
        }

        return shop;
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

    // The memberships of an account, without any shop it runs: whoever runs a shop is not its
    // customer.
    private IQueryable<ShopCustomer> CardsOf(string userId)
    {
        var run = db.ShopsRunBy(userId);

        // Across shops on purpose: these are the account's own memberships, and they decide which
        // shops its pages may be about.
        return db.ShopCustomers.IgnoreQueryFilters()
            .Where(member => member.CustomerId == userId && !run.Contains(member.ShopId));
    }
}

// A shop as its customers can reach it. ContactEmail is null when its barber gave none.
public sealed record ShopContact(string Name, string? ContactEmail);

public static class ShopAdminQueries
{
    // The numbers of the shops an account runs. Matched by email address, once that is proven.
    public static IQueryable<int> ShopsRunBy(this ApplicationDbContext db, string userId) =>
        from user in db.Users
        where user.Id == userId && user.EmailConfirmed
        join admin in db.ShopAdmins on user.NormalizedEmail equals admin.NormalizedEmail
        select admin.ShopId;
}
