using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// The card rules. The points of a card are not stored anywhere: they follow from the
// stored visits and manual changes. pointsNeeded is what fills a card at the shop it is for
// (Shop.PointsNeeded).
public static class LoyaltyCard
{
    // A visit with a full card is the free one: it adds no point and the card starts again.
    public static bool IsFreeVisit(int pointsBefore, int pointsNeeded) => pointsBefore >= pointsNeeded;

    public static int AfterVisit(int pointsBefore, int pointsNeeded) =>
        IsFreeVisit(pointsBefore, pointsNeeded) ? 0 : pointsBefore + 1;

    public static int AfterAdjustment(int pointsBefore, PointAdjustment adjustment, int pointsNeeded) =>
        adjustment.Kind switch
        {
            PointAdjustmentKind.Correction => Math.Clamp(pointsBefore + adjustment.Value, 0, pointsNeeded),
            PointAdjustmentKind.PaperCard => adjustment.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(adjustment), adjustment.Kind, "Unknown kind of change."),
        };

    // The whole history in the order it happened, with the points after each entry.
    public static IEnumerable<CardEvent> History(
        IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments, int pointsNeeded)
    {
        var points = 0;
        var entries = visits
            .Select(visit => (At: visit.VisitedAt, Adjustment: (PointAdjustment?)null))
            .Concat(adjustments.Select(adjustment => (At: adjustment.CreatedAt, Adjustment: (PointAdjustment?)adjustment)))
            .OrderBy(entry => entry.At);

        foreach (var (at, adjustment) in entries)
        {
            var isFreeVisit = adjustment is null && IsFreeVisit(points, pointsNeeded);
            points = adjustment is null
                ? AfterVisit(points, pointsNeeded)
                : AfterAdjustment(points, adjustment, pointsNeeded);
            yield return new CardEvent(at, adjustment, isFreeVisit, points);
        }
    }

    // The points on the card now.
    public static int Points(
        IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments, int pointsNeeded) =>
        History(visits, adjustments, pointsNeeded).LastOrDefault()?.PointsAfter ?? 0;
}

// One entry in the history of a card: a visit, or a manual change when Adjustment is filled.
public sealed record CardEvent(DateTimeOffset At, PointAdjustment? Adjustment, bool IsFreeVisit, int PointsAfter);
