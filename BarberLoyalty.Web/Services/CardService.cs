using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// The loyalty program of a shop today: how many points fill a card, and what the free visit gives.
// Reward is null for the usual one (see Rewards).
public sealed record LoyaltyProgram(int PointsNeeded, string? Reward);

// A card as it is now: the points on it, the number the shop needs today, and when its latest
// visit or change was.
public sealed record CardState(int Points, int PointsNeeded, DateTimeOffset? LastEntryAt)
{
    // The time a new entry gets: now, but always after the ones that are there. The latest entry
    // is the one that says what is on the card, also if a clock was ever set back.
    public DateTimeOffset NextEntryAt(DateTimeOffset now) =>
        LastEntryAt is { } last && now <= last ? last.AddTicks(1) : now;
}

// Reads a customer's card at the current shop and records the manual changes of its barber.
// Manual changes are not visits, so they never count for the daily limit.
public sealed class CardService(ApplicationDbContext db, ICurrentShop currentShop, TimeProvider clock)
{
    // How often a visit or change is worked out again when another one lands on the same card at
    // the same moment.
    public const int Attempts = 3;

    // The loyalty program of the current shop.
    public Task<LoyaltyProgram> GetProgramAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.Require();
        return db.Shops
            .Where(shop => shop.Id == shopId)
            .Select(shop => new LoyaltyProgram(shop.PointsNeeded, shop.Reward))
            .SingleAsync(cancellationToken);
    }

    // How many points fill a card at the current shop.
    public async Task<int> GetPointsNeededAsync(CancellationToken cancellationToken = default) =>
        (await GetProgramAsync(cancellationToken)).PointsNeeded;

    public async Task<int> GetPointsAsync(string customerId, CancellationToken cancellationToken = default) =>
        (await GetStateAsync(customerId, cancellationToken)).Points;

    // What the latest visit or change left on the card is what is on it now.
    public async Task<CardState> GetStateAsync(string customerId, CancellationToken cancellationToken = default)
    {
        var pointsNeeded = await GetPointsNeededAsync(cancellationToken);
        var visit = await db.Visits.AsNoTracking()
            .Where(visit => visit.CustomerId == customerId)
            .OrderByDescending(visit => visit.VisitedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var adjustment = await db.PointAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.CustomerId == customerId)
            .OrderByDescending(adjustment => adjustment.CreatedAt)
            .ThenByDescending(adjustment => adjustment.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var last = LoyaltyCard
            .History(visit is null ? [] : [visit], adjustment is null ? [] : [adjustment])
            .LastOrDefault();
        return new CardState(LoyaltyCard.PointsNow(last, pointsNeeded), pointsNeeded, last?.At);
    }

    // Adds (positive) or removes (negative) points to fix a mistake.
    // Changes nothing and returns false when the card would end up below 0 or above full.
    public Task<bool> TryCorrectAsync(string customerId, int change, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(change);

        return TryRecordAsync(customerId, PointAdjustmentKind.Correction, change, cancellationToken);
    }

    // Sets the points when a paper card moves into the app.
    public async Task SetFromPaperCardAsync(string customerId, int points, CancellationToken cancellationToken = default)
    {
        if (!await TryRecordAsync(customerId, PointAdjustmentKind.PaperCard, points, cancellationToken))
        {
            throw new ArgumentOutOfRangeException(nameof(points), points, "A card cannot hold that many points.");
        }
    }

    private async Task<bool> TryRecordAsync(
        string customerId, PointAdjustmentKind kind, int value, CancellationToken cancellationToken)
    {
        var shopId = currentShop.Require();

        for (var attempt = 1; ; attempt++)
        {
            // Read before the points: when a visit or change lands after this, saving fails.
            var member = await db.ShopCustomers.SingleAsync(row => row.CustomerId == customerId, cancellationToken);
            var card = await GetStateAsync(customerId, cancellationToken);
            var points = LoyaltyCard.AfterAdjustment(card.Points, kind, value);
            if (points < 0 || points > card.PointsNeeded)
            {
                return false;
            }

            member.CardVersion++;
            db.PointAdjustments.Add(new PointAdjustment
            {
                ShopId = shopId,
                CustomerId = customerId,
                CreatedAt = card.NextEntryAt(clock.GetUtcNow()),
                Kind = kind,
                Value = value,
                PointsAfter = points,
                PointsNeeded = card.PointsNeeded,
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException) when (attempt < Attempts)
            {
                // The card changed in the meantime: read it again.
                db.ChangeTracker.Clear();
            }
        }
    }
}
