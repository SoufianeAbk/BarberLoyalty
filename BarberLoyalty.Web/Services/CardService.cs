using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// Reads a customer's card at the current shop and records the manual changes of its barber.
// Manual changes are not visits, so they never count for the daily limit.
public sealed class CardService(ApplicationDbContext db, ICurrentShop currentShop, TimeProvider clock)
{
    // How many points fill a card at the current shop.
    public Task<int> GetPointsNeededAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.Require();
        return db.Shops
            .Where(shop => shop.Id == shopId)
            .Select(shop => shop.PointsNeeded)
            .SingleAsync(cancellationToken);
    }

    public Task<int> GetPointsAsync(string customerId, CancellationToken cancellationToken = default) =>
        PointsUntilAsync(customerId, DateTimeOffset.MaxValue, cancellationToken);

    // The points the card had just before an earlier moment.
    public Task<int> GetPointsBeforeAsync(
        string customerId, DateTimeOffset moment, CancellationToken cancellationToken = default) =>
        PointsUntilAsync(customerId, moment, cancellationToken);

    private async Task<int> PointsUntilAsync(
        string customerId, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var pointsNeeded = await GetPointsNeededAsync(cancellationToken);
        var visits = await db.Visits.AsNoTracking()
            .Where(visit => visit.CustomerId == customerId && visit.VisitedAt < end)
            .ToListAsync(cancellationToken);
        var adjustments = await db.PointAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.CustomerId == customerId && adjustment.CreatedAt < end)
            .ToListAsync(cancellationToken);

        return LoyaltyCard.Points(visits, adjustments, pointsNeeded);
    }

    // Adds (positive) or removes (negative) points to fix a mistake.
    // Changes nothing and returns false when the card would end up below 0 or above full.
    public async Task<bool> TryCorrectAsync(string customerId, int change, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(change);

        var newPoints = await GetPointsAsync(customerId, cancellationToken) + change;
        if (newPoints < 0 || newPoints > await GetPointsNeededAsync(cancellationToken))
        {
            return false;
        }

        await RecordAsync(customerId, PointAdjustmentKind.Correction, change, cancellationToken);
        return true;
    }

    // Sets the points when a paper card moves into the app.
    public async Task SetFromPaperCardAsync(string customerId, int points, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(points, await GetPointsNeededAsync(cancellationToken));

        await RecordAsync(customerId, PointAdjustmentKind.PaperCard, points, cancellationToken);
    }

    private async Task RecordAsync(
        string customerId, PointAdjustmentKind kind, int value, CancellationToken cancellationToken)
    {
        db.PointAdjustments.Add(new PointAdjustment
        {
            ShopId = currentShop.Require(),
            CustomerId = customerId,
            CreatedAt = clock.GetUtcNow(),
            Kind = kind,
            Value = value,
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
