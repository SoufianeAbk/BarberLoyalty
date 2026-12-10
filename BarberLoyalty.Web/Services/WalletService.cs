using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// One card in a customer's list. Reward is what the shop gives for a full card, null for the
// usual one. IsDisabled says that the platform has switched the shop off for now.
public sealed record CardSummary(
    int ShopId, string ShopName, int Points, int PointsNeeded, string? Reward, bool IsDisabled);

// All cards of one customer, one for each shop they joined. It only ever reads the rows of the
// account it is asked about.
public sealed class WalletService(ApplicationDbContext db, ShopAccess shops)
{
    // With each shop's name as it is stored. The page decides how to show and sort them.
    public async Task<IReadOnlyList<CardSummary>> ListAsync(
        string customerId, CancellationToken cancellationToken = default)
    {
        var ids = await shops.FindCardShopsAsync(customerId, cancellationToken);
        var joined = await db.Shops.AsNoTracking()
            .Where(shop => ids.Contains(shop.Id))
            .OrderBy(shop => shop.Id)
            .ToListAsync(cancellationToken);

        // Across shops on purpose: the customer's own visits and point changes, in two queries.
        var visits = (await db.Visits.IgnoreQueryFilters().AsNoTracking()
                .Where(visit => visit.CustomerId == customerId)
                .ToListAsync(cancellationToken))
            .ToLookup(visit => visit.ShopId);
        var adjustments = (await db.PointAdjustments.IgnoreQueryFilters().AsNoTracking()
                .Where(adjustment => adjustment.CustomerId == customerId)
                .ToListAsync(cancellationToken))
            .ToLookup(adjustment => adjustment.ShopId);

        return joined
            .Select(shop => new CardSummary(
                shop.Id,
                shop.Name,
                LoyaltyCard.Points(visits[shop.Id], adjustments[shop.Id], shop.PointsNeeded),
                shop.PointsNeeded,
                shop.Reward,
                shop.IsDisabled))
            .ToList();
    }
}
