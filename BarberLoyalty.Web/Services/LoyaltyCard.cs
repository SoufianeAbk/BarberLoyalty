using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// The card rules. What a visit or a manual change does to a card is worked out when it happens and
// stored with it, so a shop that changes its program does not change what already happened.
// pointsNeeded is what fills a card at the shop it is for (Shop.PointsNeeded).
public static class LoyaltyCard
{
    // A visit with a full card is the free one: it adds no point and the card starts again.
    public static bool IsFreeVisit(int pointsBefore, int pointsNeeded) => pointsBefore >= pointsNeeded;

    public static int AfterVisit(int pointsBefore, int pointsNeeded) =>
        IsFreeVisit(pointsBefore, pointsNeeded) ? 0 : pointsBefore + 1;

    // The points after a manual change. A correction adds or removes them, and a paper card sets
    // them. This can be outside 0 to full: whoever records a change refuses that.
    public static int AfterAdjustment(int pointsBefore, PointAdjustmentKind kind, int value) =>
        kind switch
        {
            PointAdjustmentKind.Correction => pointsBefore + value,
            PointAdjustmentKind.PaperCard => value,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of change."),
        };

    // The points on a card today, when the shop needs pointsNeeded. last is its latest visit or
    // change, and null for a new card. A card that was full stays full: the free visit was earned,
    // also when the shop asks for more points since. Any other card keeps its points, and is full
    // when the shop now asks for no more than that.
    public static int PointsNow(CardEvent? last, int pointsNeeded) =>
        last is null ? 0
        : IsFreeVisit(last.PointsAfter, last.PointsNeeded) ? pointsNeeded
        : Math.Min(last.PointsAfter, pointsNeeded);

    // The whole history in the order it happened, each entry with what it did at the time.
    public static IEnumerable<CardEvent> History(
        IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments) =>
        visits
            .Select(visit => new CardEvent(
                visit.VisitedAt, null, visit.IsFreeVisit, visit.PointsAfter, visit.PointsNeeded))
            .Concat(adjustments.Select(adjustment => new CardEvent(
                adjustment.CreatedAt, adjustment, false, adjustment.PointsAfter, adjustment.PointsNeeded)))
            .OrderBy(entry => entry.At);

    // The points on the card now.
    public static int Points(
        IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments, int pointsNeeded) =>
        PointsNow(History(visits, adjustments).LastOrDefault(), pointsNeeded);
}

// One entry in the history of a card: a visit, or a manual change when Adjustment is filled.
// PointsAfter is what the card had after it, out of PointsNeeded: the number of the shop then.
public sealed record CardEvent(
    DateTimeOffset At, PointAdjustment? Adjustment, bool IsFreeVisit, int PointsAfter, int PointsNeeded);
