using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// What a shop is called, where questions about it go, its loyalty card, and where it is and its
// phone number. ContactEmail, Address and Phone are null when there is none, and Reward when the
// shop gives the usual one.
public sealed record ShopSettings(
    string Name,
    string? ContactEmail,
    int PointsNeeded,
    string? Reward,
    string? Address = null,
    string? Phone = null);

// The settings of the current shop, which its barber changes. There is no way to name a shop
// here: it is always the current one.
public sealed class ShopSettingsService(ApplicationDbContext db, ICurrentShop currentShop)
{
    public Task<ShopSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.Require();
        return db.Shops
            .Where(shop => shop.Id == shopId)
            .Select(shop => new ShopSettings(
                shop.Name, shop.ContactEmail, shop.PointsNeeded, shop.Reward, shop.Address, shop.Phone))
            .SingleAsync(cancellationToken);
    }

    // A new number of points counts from now on: what already happened on a card was stored when
    // it happened, and stays as it was.
    public async Task SaveAsync(ShopSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.Name);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.PointsNeeded, Shop.MinPointsNeeded);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(settings.PointsNeeded, Shop.MaxPointsNeeded);

        var shopId = currentShop.Require();
        var shop = await db.Shops.SingleAsync(row => row.Id == shopId, cancellationToken);
        shop.Name = settings.Name;
        shop.ContactEmail = settings.ContactEmail;
        shop.PointsNeeded = settings.PointsNeeded;
        shop.Reward = settings.Reward;
        shop.Address = settings.Address;
        shop.Phone = settings.Phone;
        await db.SaveChangesAsync(cancellationToken);
    }
}
